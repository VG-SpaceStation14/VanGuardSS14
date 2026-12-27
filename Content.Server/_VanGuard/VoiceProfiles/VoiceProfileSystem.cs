using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Corvax.Interfaces.Shared;
using Content.Server.Database;
using Content.Shared.Corvax.CCCVars;
using Content.Shared._VanGuard.VoiceProfiles;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     SS14-side owner of voice profile slots, ownership checks, sponsor limits
///     and the randomization cooldown.  TTS only stores immutable recipes and
///     the names of temporary drafts.
/// </summary>
public sealed partial class VoiceProfileSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ISharedSponsorsManager _sponsors = default!;
    [Dependency] private VoiceProfileApiClient _api = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private ISawmill _sawmill = default!;
    private readonly ConcurrentDictionary<NetUserId, SemaphoreSlim> _accountLocks = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
    };

    private const int MaxSlotNameLength = 64;
    private const string DateFormat = "O";

    public override void Initialize()
    {
        _sawmill = Logger.GetSawmill("tts.voice_profiles");
        // Warm the renderer version used in the TTSManager cache key.  Failure
        // is not fatal; the old value remains in use until the first response.
        _ = RefreshMetaAsync();
    }

    private async Task RefreshMetaAsync()
    {
        try
        {
            await _api.RefreshMetaAsync();
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Could not refresh TTS voice pipeline metadata: {e}");
        }
    }

    private SemaphoreSlim GetLock(NetUserId userId)
        => _accountLocks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));

    private bool IsEnabled()
    {
        return _cfg.GetCVar(CCCVars.TTSEnabled)
               && !string.IsNullOrWhiteSpace(_cfg.GetCVar(CCCVars.TTSApiUrl))
               && !string.IsNullOrWhiteSpace(_cfg.GetCVar(CCCVars.TTSApiToken));
    }

    private async Task<VoiceProfileAccountData> LoadAccountAsync(NetUserId userId)
    {
        string? raw;
        try
        {
            raw = await _db.GetTtsVoiceDataAsync(userId);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to load voice profile account data for {userId}: {e}");
            return new VoiceProfileAccountData();
        }

        if (string.IsNullOrWhiteSpace(raw))
            return new VoiceProfileAccountData();

        try
        {
            return JsonSerializer.Deserialize<VoiceProfileAccountData>(raw, JsonOptions) ?? new VoiceProfileAccountData();
        }
        catch (JsonException e)
        {
            _sawmill.Error($"Corrupt voice profile account data for {userId}: {e}");
            return new VoiceProfileAccountData();
        }
    }

    private async Task SaveAccountAsync(NetUserId userId, VoiceProfileAccountData data)
    {
        try
        {
            await _db.SaveTtsVoiceDataAsync(userId, JsonSerializer.Serialize(data, JsonOptions));
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to save voice profile account data for {userId}: {e}");
        }
    }

    private static string OwnerId(ICommonSession session) => session.UserId.UserId.ToString();

    private static VoiceProfileRecipeData ToRecipeData(VoiceProfileApiRecipe recipe)
    {
        return new VoiceProfileRecipeData
        {
            BaseSpeaker = recipe.BaseSpeaker,
            Sex = recipe.Sex,
            PitchSemitones = recipe.PitchSemitones,
            Tempo = recipe.Tempo,
            WarmthDb = recipe.WarmthDb,
            BrightnessDb = recipe.BrightnessDb,
            ResonanceDb = recipe.ResonanceDb,
        };
    }

    private static VoiceProfileRecipeData ToRecipeData(VoiceProfileApiProfile profile)
        => ToRecipeData(profile.Recipe);

    private async Task<VoiceProfileStateEvent> BuildStateAsync(
        ICommonSession session,
        VoiceProfileAccountData data,
        VoiceProfileError error,
        string savedVoiceId = "",
        int savedSlot = -1)
    {
        var userId = session.UserId;
        var tier = _sponsors.GetServerTier(userId);
        var enabled = IsEnabled();
        var maxSlots = VoiceProfilePolicy.GetSlots(tier);

        var ev = new VoiceProfileStateEvent
        {
            Enabled = enabled,
            FineTuning = enabled && VoiceProfilePolicy.CanFineTune(tier),
            MaxSlots = maxSlots,
            UsedSlots = data.Slots.Count,
            CooldownSeconds = GetCooldownSeconds(data),
            DraftVoiceId = data.DraftVoiceId ?? string.Empty,
            Slots = data.Slots
                .OrderBy(item => item.Slot)
                .Select(item => new VoiceProfileSlotData
                {
                    Slot = item.Slot,
                    Name = item.Name,
                    VoiceId = item.VoiceId,
                    BaseSpeaker = item.BaseSpeaker,
                    Sex = item.Sex,
                })
                .ToArray(),
            BaseVoices = VoiceProfilePolicy.BaseSpeakers,
            Error = error,
            SavedVoiceId = savedVoiceId,
            SavedSlot = savedSlot,
        };

        if (enabled && !string.IsNullOrWhiteSpace(data.DraftVoiceId))
        {
            var draftResult = await _api.GetProfileAsync(data.DraftVoiceId);
            if (draftResult.Status == VoiceProfileApiStatus.Ok && draftResult.Value?.Profile != null)
            {
                ev.DraftRecipe = ToRecipeData(draftResult.Value.Profile);
            }
            else if (draftResult.Status == VoiceProfileApiStatus.NotFound)
            {
                // A temporary recipe expired.  It is no longer usable, so drop
                // the SS14 pointer rather than repeatedly querying a dead id.
                data.DraftVoiceId = null;
                ev.DraftVoiceId = string.Empty;
                await SaveAccountAsync(userId, data);
            }
            else if (draftResult.Status == VoiceProfileApiStatus.Unavailable && error == VoiceProfileError.None)
            {
                ev.Error = VoiceProfileError.TtsUnavailable;
            }
        }

        return ev;
    }

    private int GetCooldownSeconds(VoiceProfileAccountData data)
    {
        if (string.IsNullOrWhiteSpace(data.LastRandomizedAt)
            || !DateTimeOffset.TryParse(data.LastRandomizedAt, out var last))
        {
            return 0;
        }

        var cooldown = TimeSpan.FromSeconds(Math.Max(0f, _cfg.GetCVar(CCCVars.TTSVoiceRandomCooldown)));
        var remaining = last + cooldown - DateTimeOffset.UtcNow;
        return remaining <= TimeSpan.Zero ? 0 : (int) Math.Ceiling(remaining.TotalSeconds);
    }

    private void SendState(ICommonSession session, VoiceProfileStateEvent state)
    {
        RaiseNetworkEvent(state, Filter.SinglePlayer(session));
    }

    private async Task SendStateAsync(
        ICommonSession session,
        VoiceProfileAccountData data,
        VoiceProfileError error = VoiceProfileError.None,
        string savedVoiceId = "",
        int savedSlot = -1)
    {
        var state = await BuildStateAsync(session, data, error, savedVoiceId, savedSlot);
        SendState(session, state);
    }

    private async Task RunLockedAsync(
        ICommonSession session,
        Func<NetUserId, Task> action)
    {
        var userId = session.UserId;
        var gate = GetLock(userId);
        await gate.WaitAsync();
        try
        {
            await action(userId);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Voice profile operation failed for {userId}: {e}");
            // Best effort: tell the client the service is unavailable instead
            // of letting an async-void network handler crash the server tick.
            try
            {
                var data = await LoadAccountAsync(userId);
                await SendStateAsync(session, data, VoiceProfileError.TtsUnavailable);
            }
            catch
            {
                // The client will refresh state on the next open.
            }
        }
        finally
        {
            gate.Release();
        }
    }

    [SubscribeNetworkEvent]
    private async void OnRequestState(RequestVoiceProfileStateEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data, IsEnabled() ? VoiceProfileError.None : VoiceProfileError.TtsDisabled);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnRandomize(RandomizeVoiceProfileEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            if (!IsEnabled())
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsDisabled);
                return;
            }

            if (GetCooldownSeconds(data) > 0)
            {
                await SendStateAsync(session, data, VoiceProfileError.Cooldown);
                return;
            }

            if (ev.Sex is not ("Male" or "Female"))
            {
                await SendStateAsync(session, data, VoiceProfileError.InvalidRecipe);
                return;
            }

            var result = await _api.RandomDraftAsync(OwnerId(session), ev.Sex, null);
            if (result.Status != VoiceProfileApiStatus.Ok || result.Value?.Profile == null)
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsUnavailable);
                return;
            }

            data.DraftVoiceId = result.Value.Profile.VoiceId;
            data.LastRandomizedAt = DateTimeOffset.UtcNow.ToString(DateFormat);
            await SaveAccountAsync(userId, data);
            await SendStateAsync(session, data);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnConfigureDraft(ConfigureVoiceProfileDraftEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            if (!IsEnabled())
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsDisabled);
                return;
            }

            var tier = _sponsors.GetServerTier(userId);
            if (!VoiceProfilePolicy.CanFineTune(tier))
            {
                await SendStateAsync(session, data, VoiceProfileError.NotSponsored);
                return;
            }

            if (string.IsNullOrWhiteSpace(data.DraftVoiceId))
            {
                await SendStateAsync(session, data, VoiceProfileError.NoDraft);
                return;
            }

            var result = await _api.ConfigureDraftAsync(OwnerId(session), data.DraftVoiceId, ev.Recipe);
            if (result.Status == VoiceProfileApiStatus.NotFound)
            {
                data.DraftVoiceId = null;
                await SaveAccountAsync(userId, data);
                await SendStateAsync(session, data, VoiceProfileError.DraftExpired);
                return;
            }

            if (result.Status != VoiceProfileApiStatus.Ok)
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsUnavailable);
                return;
            }

            await SendStateAsync(session, data);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnBeginEdit(BeginEditVoiceProfileSlotEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            if (!IsEnabled())
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsDisabled);
                return;
            }

            var tier = _sponsors.GetServerTier(userId);
            if (!VoiceProfilePolicy.CanFineTune(tier))
            {
                await SendStateAsync(session, data, VoiceProfileError.NotSponsored);
                return;
            }

            var slot = data.FindSlot(ev.Slot);
            if (slot == null)
            {
                await SendStateAsync(session, data, VoiceProfileError.SlotNotFound);
                return;
            }

            var result = await _api.RandomDraftAsync(OwnerId(session), slot.Sex, slot.VoiceId);
            if (result.Status != VoiceProfileApiStatus.Ok || result.Value?.Profile == null)
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsUnavailable);
                return;
            }

            data.DraftVoiceId = result.Value.Profile.VoiceId;
            await SaveAccountAsync(userId, data);
            await SendStateAsync(session, data);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnSave(SaveVoiceProfileEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            if (!IsEnabled())
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsDisabled);
                return;
            }

            var tier = _sponsors.GetServerTier(userId);
            var maxSlots = VoiceProfilePolicy.GetSlots(tier);

            // A downgrade never deletes existing profiles.  It does block new
            // saves and replacements until the account is back within its limit.
            if (data.Slots.Count > maxSlots)
            {
                await SendStateAsync(session, data, VoiceProfileError.QuotaExceeded);
                return;
            }

            if (string.IsNullOrWhiteSpace(data.DraftVoiceId))
            {
                await SendStateAsync(session, data, VoiceProfileError.NoDraft);
                return;
            }

            var name = (ev.Name ?? string.Empty).Trim();
            if (name.Length == 0)
                name = "Voice";
            if (name.Length > MaxSlotNameLength)
            {
                await SendStateAsync(session, data, VoiceProfileError.InvalidName);
                return;
            }

            var target = ev.Slot;

            if (target == -1)
            {
                target = data.LowestFreeSlot(maxSlots);
                if (target < 0)
                {
                    await SendStateAsync(session, data, VoiceProfileError.QuotaExceeded);
                    return;
                }
            }

            var existing = data.FindSlot(target);
            if (!ev.Replace && existing != null)
            {
                await SendStateAsync(session, data, VoiceProfileError.SlotOccupied);
                return;
            }

            if (existing == null)
            {
                if (target < 0
                    || target >= maxSlots
                    || !VoiceProfilePolicy.CanCreateSlot(data.Slots.Count, maxSlots))
                {
                    await SendStateAsync(session, data, VoiceProfileError.QuotaExceeded);
                    return;
                }
            }
            else if (!VoiceProfilePolicy.CanReplaceSlot(data.Slots.Count, maxSlots))
            {
                await SendStateAsync(session, data, VoiceProfileError.QuotaExceeded);
                return;
            }

            var result = await _api.SaveDraftAsync(OwnerId(session), data.DraftVoiceId, name);
            if (result.Status == VoiceProfileApiStatus.NotFound)
            {
                data.DraftVoiceId = null;
                await SaveAccountAsync(userId, data);
                await SendStateAsync(session, data, VoiceProfileError.DraftExpired);
                return;
            }

            if (result.Status != VoiceProfileApiStatus.Ok || result.Value?.Profile == null)
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsUnavailable);
                return;
            }

            var profile = result.Value.Profile;
            var stored = existing ?? new StoredVoiceProfileSlot
            {
                Slot = target,
                CreatedAt = DateTimeOffset.UtcNow.ToString(DateFormat),
            };
            stored.Slot = target;
            stored.Name = profile.Name;
            stored.VoiceId = profile.VoiceId;
            stored.BaseSpeaker = profile.Recipe.BaseSpeaker;
            stored.Sex = profile.Sex;

            if (existing == null)
                data.Slots.Add(stored);

            data.DraftVoiceId = null;
            await SaveAccountAsync(userId, data);
            await SendStateAsync(session, data, VoiceProfileError.None, profile.VoiceId, target);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnRename(RenameVoiceProfileSlotEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            var slot = data.FindSlot(ev.Slot);
            if (slot == null)
            {
                await SendStateAsync(session, data, VoiceProfileError.SlotNotFound);
                return;
            }

            var name = (ev.Name ?? string.Empty).Trim();
            if (name.Length == 0 || name.Length > MaxSlotNameLength)
            {
                await SendStateAsync(session, data, VoiceProfileError.InvalidName);
                return;
            }

            // The SS14 slot name is authoritative.  The profile name in TTS is
            // mirrored for diagnostics/public metadata, but a transient TTS
            // outage must not prevent the player from renaming their slot.
            slot.Name = name;
            await SaveAccountAsync(userId, data);
            var result = await _api.RenameProfileAsync(OwnerId(session), slot.VoiceId, name);
            if (result.Status == VoiceProfileApiStatus.Forbidden)
            {
                await SendStateAsync(session, data, VoiceProfileError.NotOwner);
                return;
            }

            await SendStateAsync(session, data);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnDelete(DeleteVoiceProfileSlotEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            var slot = data.FindSlot(ev.Slot);
            if (slot == null)
            {
                await SendStateAsync(session, data, VoiceProfileError.SlotNotFound);
                return;
            }

            var result = await _api.DeleteProfileAsync(OwnerId(session), slot.VoiceId);
            if (result.Status == VoiceProfileApiStatus.Unavailable)
            {
                await SendStateAsync(session, data, VoiceProfileError.TtsUnavailable);
                return;
            }

            if (result.Status == VoiceProfileApiStatus.Forbidden)
            {
                await SendStateAsync(session, data, VoiceProfileError.NotOwner);
                return;
            }

            data.Slots.Remove(slot);
            await SaveAccountAsync(userId, data);
            await SendStateAsync(session, data);
        });
    }
}
