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
using Content.Server.Preferences.Managers;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Humanoid;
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
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private ISharedSponsorsManager _sponsors = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private ISawmill _sawmill = default!;
    private readonly ConcurrentDictionary<NetUserId, SemaphoreSlim> _accountLocks = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
    };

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

    private Sex GetCharacterSex(NetUserId userId)
    {
        // The selected character profile is the authoritative game state.  A
        // client-side toggle or a direct Randomize request cannot change it.
        return _preferences.GetPreferencesOrNull(userId)?.SelectedCharacter.Sex ?? Sex.Male;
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
            var data = JsonSerializer.Deserialize<VoiceProfileAccountData>(raw, JsonOptions) ?? new VoiceProfileAccountData();
            data.DraftVoiceIds ??= new List<string>();
            if (!string.IsNullOrWhiteSpace(data.DraftVoiceId))
            {
                if (!data.DraftVoiceIds.Contains(data.DraftVoiceId))
                    data.DraftVoiceIds.Insert(0, data.DraftVoiceId);
                data.DraftVoiceId = null;
            }

            return data;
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

    private static HashSet<string> GetActiveNames(
        VoiceProfileAccountData data,
        IReadOnlyDictionary<string, DbVoiceProfile> byId)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var slot in data.Slots)
        {
            if (byId.TryGetValue(slot.VoiceId, out var profile) && !string.IsNullOrWhiteSpace(profile.Name))
                names.Add(profile.Name);
        }

        foreach (var draftId in data.DraftVoiceIds)
        {
            if (byId.TryGetValue(draftId, out var draft) && !string.IsNullOrWhiteSpace(draft.Name))
                names.Add(draft.Name);
        }

        return names;
    }

    private static bool PruneDraftIds(
        VoiceProfileAccountData data,
        IReadOnlyDictionary<string, DbVoiceProfile> byId,
        DateTime now)
    {
        var active = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in data.DraftVoiceIds)
        {
            if (!seen.Add(id))
                continue;
            if (byId.TryGetValue(id, out var draft) && draft.IsDraft && !IsExpired(draft, now))
                active.Add(id);
        }

        var changed = active.Count != data.DraftVoiceIds.Count;
        if (!changed)
        {
            for (var i = 0; i < active.Count; i++)
            {
                if (active[i] == data.DraftVoiceIds[i])
                    continue;
                changed = true;
                break;
            }
        }

        if (changed)
            data.DraftVoiceIds = active;
        return changed;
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
        string name,
        VoiceProfileRecipeData recipe,
        DateTime now)
    {
        var draft = new DbVoiceProfile
        {
            VoiceId = await NewVoiceIdAsync(true),
            Owner = userId.UserId,
            Name = name,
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

        if (PruneDraftIds(data, byId, now))
            accountChanged = true;

        var usedNames = GetActiveNames(data, byId);
        var drafts = new List<VoiceProfileDraftData>();
        var rng = new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
        foreach (var draftId in data.DraftVoiceIds)
        {
            if (!byId.TryGetValue(draftId, out var draft) || !draft.IsDraft || IsExpired(draft, now))
                continue;

            var recipe = ToRecipeData(draft);
            if (!VoiceProfileRecipeRules.IsValid(recipe))
                continue;

            if (string.IsNullOrWhiteSpace(draft.Name))
            {
                draft.Name = VoiceProfileNameGenerator.Generate(rng, usedNames);
                usedNames.Add(draft.Name);
                await _db.RenameVoiceProfileAsync(userId, draft.VoiceId, draft.Name);
            }

            drafts.Add(new VoiceProfileDraftData
            {
                VoiceId = draft.VoiceId,
                Name = draft.Name,
                Recipe = recipe,
            });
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
            MaxDrafts = MaxDraftsPerOwner,
            Drafts = drafts.ToArray(),
            Slots = slots.ToArray(),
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

            if (!VoiceProfilePolicy.CanGenerateSex(GetCharacterSex(userId), ev.Sex))
            {
                await SendStateAsync(session, data, VoiceProfileError.SexMismatch);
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
            var byId = owned.ToDictionary(profile => profile.VoiceId);
            PruneDraftIds(data, byId, now);

            if (data.DraftVoiceIds.Count >= MaxDraftsPerOwner)
            {
                await SendStateAsync(session, data, VoiceProfileError.DraftLimitReached);
                return;
            }

            var recent = owned
                .OrderByDescending(profile => profile.CreatedAt)
                .Take(64)
                .Select(profile => RecipeFingerprint(ToRecipeData(profile)))
                .ToHashSet();

            var rng = new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
            var recipe = VoiceProfileRandomizer.RandomRecipe(ev.Sex, rng);
            for (var attempt = 0; attempt < 16 && recent.Contains(RecipeFingerprint(recipe)); attempt++)
                recipe = VoiceProfileRandomizer.RandomRecipe(ev.Sex, rng);

            var name = VoiceProfileNameGenerator.Generate(rng, GetActiveNames(data, byId));
            var draft = await AddDraftAsync(userId, name, recipe, now);
            data.DraftVoiceIds.Insert(0, draft.VoiceId);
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

            if (!VoiceProfilePolicy.CanGenerateSex(GetCharacterSex(userId), ev.Recipe.Sex))
            {
                await SendStateAsync(session, data, VoiceProfileError.SexMismatch);
                return;
            }

            if (string.IsNullOrWhiteSpace(ev.DraftVoiceId)
                || !data.DraftVoiceIds.Contains(ev.DraftVoiceId))
            {
                await SendStateAsync(session, data, VoiceProfileError.NoDraft);
                return;
            }

            var now = DateTime.UtcNow;
            var draft = await _db.GetVoiceProfileAsync(ev.DraftVoiceId);
            if (draft == null || draft.Owner != userId.UserId || !draft.IsDraft || IsExpired(draft, now))
            {
                if (draft != null && draft.Owner == userId.UserId)
                    await _db.DeleteVoiceProfileAsync(userId, draft.VoiceId);
                data.DraftVoiceIds.Remove(ev.DraftVoiceId);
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

            if (!VoiceProfilePolicy.CanGenerateSex(GetCharacterSex(userId), recipe.Sex))
            {
                await SendStateAsync(session, data, VoiceProfileError.SexMismatch);
                return;
            }

            var now = DateTime.UtcNow;
            await _db.DeleteExpiredVoiceDraftsAsync(now);
            var owned = await _db.GetVoiceProfilesAsync(userId);
            var byId = owned.ToDictionary(profile => profile.VoiceId);
            PruneDraftIds(data, byId, now);
            if (data.DraftVoiceIds.Count >= MaxDraftsPerOwner)
            {
                await SendStateAsync(session, data, VoiceProfileError.DraftLimitReached);
                return;
            }

            var rng = new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
            var name = VoiceProfileNameGenerator.Generate(rng, GetActiveNames(data, byId));
            var draft = await AddDraftAsync(userId, name, recipe, now);
            data.DraftVoiceIds.Insert(0, draft.VoiceId);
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

            if (string.IsNullOrWhiteSpace(ev.DraftVoiceId)
                || !data.DraftVoiceIds.Contains(ev.DraftVoiceId))
            {
                await SendStateAsync(session, data, VoiceProfileError.NoDraft);
                return;
            }

            var now = DateTime.UtcNow;
            var draft = await _db.GetVoiceProfileAsync(ev.DraftVoiceId);
            if (draft == null || draft.Owner != userId.UserId || !draft.IsDraft || IsExpired(draft, now))
            {
                if (draft != null && draft.Owner == userId.UserId)
                    await _db.DeleteVoiceProfileAsync(userId, draft.VoiceId);
                data.DraftVoiceIds.Remove(ev.DraftVoiceId);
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

            var name = draft.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                var owned = await _db.GetVoiceProfilesAsync(userId);
                var byId = owned.ToDictionary(profile => profile.VoiceId);
                var rng = new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
                name = VoiceProfileNameGenerator.Generate(rng, GetActiveNames(data, byId));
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

            data.DraftVoiceIds.Remove(draft.VoiceId);
            await SaveAccountAsync(userId, data);
            await SendStateAsync(session, data, VoiceProfileError.None, profile.VoiceId, target);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnDiscardDraft(DiscardVoiceProfileDraftEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            if (string.IsNullOrWhiteSpace(ev.DraftVoiceId)
                || !data.DraftVoiceIds.Contains(ev.DraftVoiceId))
            {
                await SendStateAsync(session, data, VoiceProfileError.DraftExpired);
                return;
            }

            await _db.DeleteVoiceProfileAsync(userId, ev.DraftVoiceId);
            data.DraftVoiceIds.Remove(ev.DraftVoiceId);
            await SaveAccountAsync(userId, data);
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
