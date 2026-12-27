using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Corvax.Interfaces.Shared;
using Content.Server.Database;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Corvax.CCCVars;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Player;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     SS14-side owner of voice profiles, slots, ownership checks, sponsor
///     limits and the randomization cooldown.  Recipes and temporary drafts are
///     stored in the main SS14 database; TTS is a stateless renderer.
/// </summary>
public sealed partial class VoiceProfileSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ISharedSponsorsManager _sponsors = default!;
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
    private const int MaxDraftsPerOwner = 8;
    private static readonly TimeSpan DraftTtl = TimeSpan.FromHours(24);

    public override void Initialize()
    {
        // No TTS or database access here.  A server with tts.enabled=false must
        // start normally; voice data is loaded lazily on client/UI demand.
        _sawmill = Logger.GetSawmill("tts.voice_profiles");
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

    private static VoiceProfileRecipeData ToRecipeData(DbVoiceProfile profile)
    {
        return new VoiceProfileRecipeData
        {
            BaseSpeaker = profile.BaseSpeaker,
            Sex = profile.Sex,
            PitchSemitones = (float) profile.PitchSemitones,
            Tempo = (float) profile.Tempo,
            WarmthDb = (float) profile.WarmthDb,
            BrightnessDb = (float) profile.BrightnessDb,
            ResonanceDb = (float) profile.ResonanceDb,
        };
    }

    private static string RecipeFingerprint(VoiceProfileRecipeData recipe)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{recipe.BaseSpeaker}|{recipe.Sex}|{recipe.PitchSemitones:0.##}|{recipe.Tempo:0.##}|{recipe.WarmthDb:0.##}|{recipe.BrightnessDb:0.##}|{recipe.ResonanceDb:0.##}");
    }

    private static bool IsExpired(DbVoiceProfile profile, DateTime now)
    {
        return profile.IsDraft && profile.ExpiresAt is { } expires && expires <= now;
    }

    private async Task<string> NewVoiceIdAsync(bool draft)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var id = draft ? VoiceProfileIdGenerator.NewDraftId() : VoiceProfileIdGenerator.NewProfileId();
            if (await _db.GetVoiceProfileAsync(id) == null)
                return id;
        }

        throw new InvalidOperationException("Could not allocate a unique voice profile id");
    }

    private async Task<DbVoiceProfile> AddDraftAsync(
        NetUserId userId,
        VoiceProfileRecipeData recipe,
        DateTime now,
        IReadOnlyList<DbVoiceProfile>? owned = null)
    {
        var rows = owned ?? await _db.GetVoiceProfilesAsync(userId);
        var drafts = rows.Where(p => p.IsDraft).OrderBy(p => p.CreatedAt).ToList();
        while (drafts.Count >= MaxDraftsPerOwner)
        {
            await _db.DeleteVoiceProfileAsync(userId, drafts[0].VoiceId);
            drafts.RemoveAt(0);
        }

        var draft = new DbVoiceProfile
        {
            VoiceId = await NewVoiceIdAsync(true),
            Owner = userId.UserId,
            Name = string.Empty,
            BaseSpeaker = recipe.BaseSpeaker,
            Sex = recipe.Sex,
            PitchSemitones = recipe.PitchSemitones,
            Tempo = recipe.Tempo,
            WarmthDb = recipe.WarmthDb,
            BrightnessDb = recipe.BrightnessDb,
            ResonanceDb = recipe.ResonanceDb,
            IsDraft = true,
            CreatedAt = now,
            ExpiresAt = now + DraftTtl,
        };
        await _db.AddVoiceProfileAsync(draft);
        return draft;
    }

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
        var now = DateTime.UtcNow;

        await _db.DeleteExpiredVoiceDraftsAsync(now);
        var owned = await _db.GetVoiceProfilesAsync(userId);
        var byId = owned.ToDictionary(profile => profile.VoiceId);

        var activeSlots = new List<StoredVoiceProfileSlot>();
        var slots = new List<VoiceProfileSlotData>();
        var accountChanged = false;

        foreach (var slot in data.Slots.OrderBy(item => item.Slot))
        {
            if (byId.TryGetValue(slot.VoiceId, out var profile) && !profile.IsDraft)
            {
                activeSlots.Add(slot);
                slots.Add(new VoiceProfileSlotData
                {
                    Slot = slot.Slot,
                    Name = profile.Name,
                    VoiceId = profile.VoiceId,
                    BaseSpeaker = profile.BaseSpeaker,
                    Sex = profile.Sex,
                });
            }
            else
            {
                accountChanged = true;
            }
        }

        if (activeSlots.Count != data.Slots.Count)
        {
            data.Slots = activeSlots;
            accountChanged = true;
        }

        VoiceProfileRecipeData? draftRecipe = null;
        if (!string.IsNullOrWhiteSpace(data.DraftVoiceId))
        {
            if (byId.TryGetValue(data.DraftVoiceId, out var draft)
                && draft.IsDraft
                && !IsExpired(draft, now))
            {
                var recipe = ToRecipeData(draft);
                if (VoiceProfileRecipeRules.IsValid(recipe))
                {
                    draftRecipe = recipe;
                }
                else
                {
                    data.DraftVoiceId = null;
                    accountChanged = true;
                }
            }
            else
            {
                data.DraftVoiceId = null;
                accountChanged = true;
            }
        }

        if (accountChanged)
            await SaveAccountAsync(userId, data);

        return new VoiceProfileStateEvent
        {
            Enabled = enabled,
            FineTuning = enabled && VoiceProfilePolicy.CanFineTune(tier),
            MaxSlots = maxSlots,
            UsedSlots = activeSlots.Count,
            CooldownSeconds = GetCooldownSeconds(data),
            DraftVoiceId = data.DraftVoiceId ?? string.Empty,
            DraftRecipe = draftRecipe,
            Slots = slots.ToArray(),
            BaseVoices = VoiceProfilePolicy.BaseSpeakers,
            Error = error,
            SavedVoiceId = savedVoiceId,
            SavedSlot = savedSlot,
        };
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
            // Best effort: tell the client instead of letting an async-void
            // network handler take down the server tick.
            try
            {
                var data = await LoadAccountAsync(userId);
                await SendStateAsync(session, data, VoiceProfileError.StorageUnavailable);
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

    /// <summary>
    ///     Resolve a public voice id to a recipe for speech/preview.  This is
    ///     intentionally not owner-restricted: management is owner-scoped, use
    ///     of an existing public voice id is not.
    /// </summary>
    public async Task<VoiceProfileRecipeData?> GetRecipeAsync(string voiceId)
    {
        try
        {
            var profile = await _db.GetVoiceProfileAsync(voiceId);
            if (profile == null)
                return null;

            var now = DateTime.UtcNow;
            if (IsExpired(profile, now))
            {
                await _db.DeleteVoiceProfileAsync(new NetUserId(profile.Owner), profile.VoiceId);
                return null;
            }

            var recipe = ToRecipeData(profile);
            return VoiceProfileRecipeRules.IsValid(recipe) ? recipe : null;
        }
        catch (Exception e)
        {
            // Speech must degrade to the legacy speaker, never take down the
            // server tick because the main database is unavailable.
            _sawmill.Error($"Could not resolve voice profile {voiceId}: {e}");
            return null;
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

            var now = DateTime.UtcNow;
            await _db.DeleteExpiredVoiceDraftsAsync(now);
            var owned = await _db.GetVoiceProfilesAsync(userId);
            var recent = owned
                .OrderByDescending(profile => profile.CreatedAt)
                .Take(64)
                .Select(profile => RecipeFingerprint(ToRecipeData(profile)))
                .ToHashSet();

            var rng = new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
            var recipe = VoiceProfileRandomizer.RandomRecipe(ev.Sex, rng);
            for (var attempt = 0; attempt < 16 && recent.Contains(RecipeFingerprint(recipe)); attempt++)
                recipe = VoiceProfileRandomizer.RandomRecipe(ev.Sex, rng);

            var draft = await AddDraftAsync(userId, recipe, now, owned);
            data.DraftVoiceId = draft.VoiceId;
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

            if (!VoiceProfileRecipeRules.IsValid(ev.Recipe))
            {
                await SendStateAsync(session, data, VoiceProfileError.InvalidRecipe);
                return;
            }

            if (string.IsNullOrWhiteSpace(data.DraftVoiceId))
            {
                await SendStateAsync(session, data, VoiceProfileError.NoDraft);
                return;
            }

            var now = DateTime.UtcNow;
            var draft = await _db.GetVoiceProfileAsync(data.DraftVoiceId);
            if (draft == null || draft.Owner != userId.UserId || !draft.IsDraft || IsExpired(draft, now))
            {
                if (draft != null && draft.Owner == userId.UserId)
                    await _db.DeleteVoiceProfileAsync(userId, draft.VoiceId);
                data.DraftVoiceId = null;
                await SaveAccountAsync(userId, data);
                await SendStateAsync(session, data, VoiceProfileError.DraftExpired);
                return;
            }

            var recipe = VoiceProfileRecipeRules.Clone(ev.Recipe);
            draft.BaseSpeaker = recipe.BaseSpeaker;
            draft.Sex = recipe.Sex;
            draft.PitchSemitones = recipe.PitchSemitones;
            draft.Tempo = recipe.Tempo;
            draft.WarmthDb = recipe.WarmthDb;
            draft.BrightnessDb = recipe.BrightnessDb;
            draft.ResonanceDb = recipe.ResonanceDb;
            if (await _db.UpdateVoiceDraftAsync(userId, draft) == null)
            {
                await SendStateAsync(session, data, VoiceProfileError.DraftExpired);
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

            var source = await _db.GetVoiceProfileAsync(slot.VoiceId);
            if (source == null || source.IsDraft || source.Owner != userId.UserId)
            {
                await SendStateAsync(session, data, VoiceProfileError.SlotNotFound);
                return;
            }

            var recipe = ToRecipeData(source);
            if (!VoiceProfileRecipeRules.IsValid(recipe))
            {
                await SendStateAsync(session, data, VoiceProfileError.InvalidRecipe);
                return;
            }

            var now = DateTime.UtcNow;
            await _db.DeleteExpiredVoiceDraftsAsync(now);
            var draft = await AddDraftAsync(userId, recipe, now);
            data.DraftVoiceId = draft.VoiceId;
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

            // A downgrade never deletes existing profiles.  It blocks new saves
            // and replacements until the account is back within its limit.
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

            var now = DateTime.UtcNow;
            var draft = await _db.GetVoiceProfileAsync(data.DraftVoiceId);
            if (draft == null || draft.Owner != userId.UserId || !draft.IsDraft || IsExpired(draft, now))
            {
                if (draft != null && draft.Owner == userId.UserId)
                    await _db.DeleteVoiceProfileAsync(userId, draft.VoiceId);
                data.DraftVoiceId = null;
                await SaveAccountAsync(userId, data);
                await SendStateAsync(session, data, VoiceProfileError.DraftExpired);
                return;
            }

            var recipe = ToRecipeData(draft);
            if (!VoiceProfileRecipeRules.IsValid(recipe))
            {
                await SendStateAsync(session, data, VoiceProfileError.InvalidRecipe);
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

            var profile = new DbVoiceProfile
            {
                VoiceId = await NewVoiceIdAsync(false),
                Owner = userId.UserId,
                Name = name,
                BaseSpeaker = recipe.BaseSpeaker,
                Sex = recipe.Sex,
                PitchSemitones = recipe.PitchSemitones,
                Tempo = recipe.Tempo,
                WarmthDb = recipe.WarmthDb,
                BrightnessDb = recipe.BrightnessDb,
                ResonanceDb = recipe.ResonanceDb,
                IsDraft = false,
                CreatedAt = now,
            };
            await _db.AddVoiceProfileAsync(profile);
            await _db.DeleteVoiceProfileAsync(userId, draft.VoiceId);

            var stored = existing ?? new StoredVoiceProfileSlot { Slot = target };
            stored.Slot = target;
            stored.VoiceId = profile.VoiceId;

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

            if (!await _db.RenameVoiceProfileAsync(userId, slot.VoiceId, name))
            {
                await SendStateAsync(session, data, VoiceProfileError.SlotNotFound);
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

            await _db.DeleteVoiceProfileAsync(userId, slot.VoiceId);
            data.Slots.Remove(slot);
            await SaveAccountAsync(userId, data);
            await SendStateAsync(session, data);
        });
    }
}
