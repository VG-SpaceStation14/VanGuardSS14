using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Chat.Prototypes;
using Content.Corvax.Interfaces.Shared;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Corvax.TTS;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     Network-facing voice profile system.  Every character owns exactly one
///     permanent voice; sponsor slots are a separate account-level preset
///     library.  SS14 is the only source of truth and TTS resolves recipes by
///     voice id through the internal lookup endpoint.
/// </summary>
public sealed partial class VoiceProfileSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private ISharedSponsorsManager _sponsors = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private VoiceProfileManager _voices = default!;

    private ISawmill _sawmill = default!;
    private readonly ConcurrentDictionary<NetUserId, SemaphoreSlim> _accountLocks = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
    };

    private const string DateFormat = "O";
    private const int MaxPresetNameLength = 64;

    public override void Initialize()
    {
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

    private bool TryGetSelected(
        NetUserId userId,
        out int slot,
        out HumanoidCharacterProfile character)
    {
        slot = -1;
        character = null!;
        var prefs = _preferences.GetPreferencesOrNull(userId);
        if (prefs == null || !prefs.Characters.TryGetValue(prefs.SelectedCharacterIndex, out var selected))
            return false;

        slot = prefs.SelectedCharacterIndex;
        character = selected;
        return true;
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
            var data = JsonSerializer.Deserialize<VoiceProfileAccountData>(raw, JsonOptions)
                       ?? new VoiceProfileAccountData();
            data.Slots ??= new List<StoredVoiceProfileSlot>();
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

    private async Task<string> NewPresetIdAsync()
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var id = VoiceProfileIdGenerator.NewProfileId();
            if (await _db.GetVoiceProfileAsync(id) == null)
                return id;
        }

        throw new InvalidOperationException("Could not allocate a unique preset id");
    }

    private async Task SyncSelectedPersonalAsync(NetUserId userId, int slot, string voiceId)
    {
        var prefs = _preferences.GetPreferencesOrNull(userId);
        if (prefs == null || !prefs.Characters.TryGetValue(slot, out var current))
            return;

        if (string.Equals(current.TTSProfile, voiceId, StringComparison.Ordinal))
            return;

        await _preferences.SetProfile(userId, slot, current.WithTtsProfile(voiceId));
    }

    private async Task<VoiceProfileStateEvent?> BuildStateAsync(
        ICommonSession session,
        VoiceProfileAccountData data,
        VoiceProfileError error,
        string savedVoiceId = "",
        int savedSlot = -1)
    {
        var userId = session.UserId;
        if (!TryGetSelected(userId, out var slot, out var character))
            return null;

        var tier = _sponsors.GetServerTier(userId);
        var maxSlots = VoiceProfilePolicy.GetSlots(tier);

        var personal = await _voices.GetPersonalAsync(userId, slot);
        if (personal == null)
        {
            var ensured = await _voices.EnsurePersonalVoiceAsync(userId, slot);
            personal = ensured?.Personal;
            if (personal != null)
                await SyncSelectedPersonalAsync(userId, slot, personal.VoiceId);
        }

        if (personal != null && !string.Equals(character.TTSProfile, personal.VoiceId, StringComparison.Ordinal))
            await SyncSelectedPersonalAsync(userId, slot, personal.VoiceId);

        var owned = await _db.GetVoiceProfilesAsync(userId);
        var byId = owned.ToDictionary(profile => profile.VoiceId, StringComparer.Ordinal);

        var validSlots = new List<StoredVoiceProfileSlot>();
        var slots = new List<VoiceProfileSlotData>();
        var seenSlots = new HashSet<int>();
        var accountChanged = false;

        foreach (var entry in data.Slots.OrderBy(item => item.Slot))
        {
            if (!seenSlots.Add(entry.Slot))
            {
                accountChanged = true;
                continue;
            }

            if (!byId.TryGetValue(entry.VoiceId, out var preset))
            {
                accountChanged = true;
                continue;
            }

            validSlots.Add(entry);
            slots.Add(new VoiceProfileSlotData
            {
                Slot = entry.Slot,
                Name = preset.Name,
                VoiceId = preset.VoiceId,
                Sex = preset.Sex,
            });
        }

        if (validSlots.Count != data.Slots.Count)
        {
            data.Slots = validSlots;
            accountChanged = true;
        }

        if (accountChanged)
            await SaveAccountAsync(userId, data);

        return new VoiceProfileStateEvent
        {
            Enabled = IsEnabled(),
            FineTuning = VoiceProfilePolicy.CanFineTune(tier),
            MaxSlots = maxSlots,
            UsedSlots = validSlots.Count,
            CooldownSeconds = GetCooldownSeconds(data),
            Personal = personal,
            Slots = slots.ToArray(),
            Error = error,
            SavedVoiceId = savedVoiceId,
            SavedSlot = savedSlot,
        };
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
        if (state != null)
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

    internal readonly record struct PresetSaveResult(
        VoiceProfileError Error,
        string VoiceId,
        int Slot);

    private static Sex ParseSex(string? sex)
    {
        return Enum.TryParse<Sex>(sex, true, out var value) ? value : Sex.Male;
    }

    // VG-Tweak Start: testable core operations.  Network handlers take the
    // selected character slot from server preferences; tests can pass the same
    // slot directly without synthesizing client network events.
    internal async Task<VoiceProfileError> RandomizePersonalForUserAsync(
        NetUserId userId,
        int slot,
        string? requestedSex = null)
    {
        var data = await LoadAccountAsync(userId);
        if (GetCooldownSeconds(data) > 0)
            return VoiceProfileError.Cooldown;

        if (!string.IsNullOrWhiteSpace(requestedSex))
        {
            if (requestedSex is not ("Male" or "Female"))
                return VoiceProfileError.InvalidRecipe;

            var character = await _db.GetVoiceProfileForCharacterAsync(userId, slot);
            if (character == null)
                return VoiceProfileError.PersonalNotFound;

            if (!VoiceProfilePolicy.CanGenerateSex(ParseSex(character.Sex), requestedSex))
                return VoiceProfileError.SexMismatch;
        }

        var result = await _voices.EnsurePersonalVoiceAsync(
            userId,
            slot,
            forceRegenerate: true,
            requestedVoiceSex: string.IsNullOrWhiteSpace(requestedSex) ? null : requestedSex);
        if (result == null)
            return VoiceProfileError.PersonalNotFound;

        data.LastRandomizedAt = DateTimeOffset.UtcNow.ToString(DateFormat);
        await SaveAccountAsync(userId, data);
        await SyncSelectedPersonalAsync(userId, slot, result.Value.Personal.VoiceId);
        return VoiceProfileError.None;
    }

    internal async Task<VoiceProfileError> ConfigurePersonalForUserAsync(
        NetUserId userId,
        int slot,
        VoiceProfileRecipeData recipe)
    {
        if (!VoiceProfilePolicy.CanFineTune(_sponsors.GetServerTier(userId)))
            return VoiceProfileError.NotSponsored;

        if (!VoiceProfileRecipeRules.IsValid(recipe))
            return VoiceProfileError.InvalidRecipe;

        var profile = await _db.GetVoiceProfileForCharacterAsync(userId, slot);
        if (profile == null)
            return VoiceProfileError.PersonalNotFound;

        if (!VoiceProfilePolicy.CanGenerateSex(ParseSex(profile.Sex), recipe.Sex))
            return VoiceProfileError.SexMismatch;

        var updated = await _voices.UpdatePersonalRecipeAsync(userId, slot, recipe);
        return updated == null ? VoiceProfileError.PersonalNotFound : VoiceProfileError.None;
    }

    internal async Task<PresetSaveResult> SavePresetForUserAsync(
        NetUserId userId,
        int characterSlot,
        int requestedSlot,
        string legacyVoiceId)
    {
        var fail = new PresetSaveResult(VoiceProfileError.None, string.Empty, -1);
        var data = await LoadAccountAsync(userId);
        if (!VoiceProfilePolicy.CanFineTune(_sponsors.GetServerTier(userId)))
            return fail with { Error = VoiceProfileError.NotSponsored };

        var personal = await _voices.GetPersonalAsync(userId, characterSlot);
        if (personal == null)
            return fail with { Error = VoiceProfileError.PersonalNotFound };

        var tier = _sponsors.GetServerTier(userId);
        var maxSlots = VoiceProfilePolicy.GetSlots(tier);
        if (data.Slots.Count >= maxSlots)
            return fail with { Error = VoiceProfileError.QuotaExceeded };

        var target = requestedSlot == -1 ? data.LowestFreeSlot(maxSlots) : requestedSlot;
        if (target < 0 || target >= maxSlots)
            return fail with { Error = VoiceProfileError.QuotaExceeded };

        if (data.FindSlot(target) != null)
            return fail with { Error = VoiceProfileError.SlotOutOfRange };

        if (!VoiceProfileLegacyVoiceTypes.TryGet(legacyVoiceId, out var legacyType)
            || !ProtoMan.TryIndex<TTSVoicePrototype>(legacyVoiceId, out var legacyPrototype)
            || !legacyPrototype.RoundStart
            || !string.Equals(legacyPrototype.Sex.ToString(), legacyType.Sex, StringComparison.Ordinal))
        {
            return fail with { Error = VoiceProfileError.InvalidVoiceType };
        }

        if (!string.Equals(personal.Recipe.Sex, legacyType.Sex, StringComparison.Ordinal))
            return fail with { Error = VoiceProfileError.SexMismatch };

        var character = await _db.GetVoiceProfileForCharacterAsync(userId, characterSlot);
        if (character == null
            || !VoiceProfilePolicy.CanGenerateSex(ParseSex(character.Sex), legacyType.Sex)
            || (!string.IsNullOrWhiteSpace(character.Voice)
                && !HumanoidCharacterProfile.CanHaveVoice(
                    legacyPrototype,
                    new ProtoId<EmoteSoundsPrototype>(character.Voice))))
        {
            return fail with { Error = VoiceProfileError.InvalidVoiceType };
        }

        var recipe = VoiceProfileRecipeRules.Clone(personal.Recipe);
        recipe.BaseSpeaker = legacyType.BaseSpeaker;
        recipe.Sex = legacyType.Sex;
        recipe.PitchSemitones = legacyType.PitchSemitones;
        if (!VoiceProfileRecipeRules.IsValid(recipe))
            return fail with { Error = VoiceProfileError.InvalidRecipe };

        var names = (await _db.GetVoiceProfilesAsync(userId)).Select(ownedPreset => ownedPreset.Name);
        var presetName = NextPresetName(VoiceProfileNameGenerator.PresetBaseName, names);

        var preset = new DbVoiceProfile
        {
            VoiceId = await NewPresetIdAsync(),
            Owner = userId.UserId,
            Name = presetName,
            IsDraft = false,
            IsArchived = false,
            CreatedAt = DateTime.UtcNow,
        };
        VoiceProfileMapping.SetPreset(preset, presetName, recipe);
        await _db.AddVoiceProfileAsync(preset);
        data.Slots.Add(new StoredVoiceProfileSlot
        {
            Slot = target,
            VoiceId = preset.VoiceId,
        });
        await SaveAccountAsync(userId, data);
        return new PresetSaveResult(VoiceProfileError.None, preset.VoiceId, target);
    }

    internal static string NextPresetName(string baseName, IEnumerable<string> usedNames)
    {
        var used = new HashSet<string>(usedNames, StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(baseName))
            return baseName;

        for (var number = 1; ; number++)
        {
            var candidate = $"{baseName} ({number})";
            if (!used.Contains(candidate))
                return candidate;
        }
    }

    internal async Task<VoiceProfileError> ApplyPresetForUserAsync(
        NetUserId userId,
        int characterSlot,
        int presetSlot)
    {
        var data = await LoadAccountAsync(userId);
        var entry = data.FindSlot(presetSlot);
        if (entry == null)
            return VoiceProfileError.SlotNotFound;

        var preset = await _db.GetActiveVoiceProfileAsync(entry.VoiceId);
        if (preset == null || preset.Owner != userId.UserId)
            return VoiceProfileError.PresetNotFound;

        var profile = await _db.GetVoiceProfileForCharacterAsync(userId, characterSlot);
        if (profile == null)
            return VoiceProfileError.PersonalNotFound;

        if (!VoiceProfilePolicy.CanGenerateSex(ParseSex(profile.Sex), preset.Sex))
            return VoiceProfileError.SexMismatch;

        var result = await _voices.ReplacePersonalVoiceAsync(
            userId,
            characterSlot,
            preset.Name,
            VoiceProfileMapping.ToRecipe(preset));
        if (result == null)
            return VoiceProfileError.PersonalNotFound;

        await SyncSelectedPersonalAsync(userId, characterSlot, result.Value.Personal.VoiceId);
        return VoiceProfileError.None;
    }

    internal async Task<VoiceProfileError> RenamePresetForUserAsync(
        NetUserId userId,
        int presetSlot,
        string name)
    {
        var cleaned = name.Trim();
        if (cleaned.Length == 0 || cleaned.Length > MaxPresetNameLength)
            return VoiceProfileError.InvalidName;

        var data = await LoadAccountAsync(userId);
        var entry = data.FindSlot(presetSlot);
        if (entry == null)
            return VoiceProfileError.SlotNotFound;

        return await _db.RenameVoiceProfileAsync(userId, entry.VoiceId, cleaned)
            ? VoiceProfileError.None
            : VoiceProfileError.PresetNotFound;
    }

    internal async Task<VoiceProfileError> DeletePresetForUserAsync(NetUserId userId, int presetSlot)
    {
        var data = await LoadAccountAsync(userId);
        var entry = data.FindSlot(presetSlot);
        if (entry == null)
            return VoiceProfileError.SlotNotFound;

        await _db.DeleteVoiceProfileAsync(userId, entry.VoiceId);
        data.Slots.Remove(entry);
        await SaveAccountAsync(userId, data);
        await _voices.InvalidateVoiceCacheAsync(entry.VoiceId);
        return VoiceProfileError.None;
    }
    // VG-Tweak End

    [SubscribeNetworkEvent]
    private async void OnRequestState(RequestVoiceProfileStateEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnRandomize(RandomizeVoiceProfileEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            if (!TryGetSelected(userId, out var slot, out _))
                return;

            var error = await RandomizePersonalForUserAsync(
                userId,
                slot,
                string.IsNullOrWhiteSpace(ev.Sex) ? null : ev.Sex);
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data, error);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnConfigure(ConfigureVoiceProfileEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            if (!TryGetSelected(userId, out var slot, out _))
                return;

            var error = await ConfigurePersonalForUserAsync(userId, slot, ev.Recipe);
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data, error);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnSavePreset(SaveVoiceProfilePresetEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            if (!TryGetSelected(userId, out var slot, out _))
                return;

            var result = await SavePresetForUserAsync(userId, slot, ev.Slot, ev.LegacyVoiceId);
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data, result.Error, result.VoiceId, result.Slot);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnApplyPreset(ApplyVoiceProfilePresetEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            if (!TryGetSelected(userId, out var slot, out _))
                return;

            var error = await ApplyPresetForUserAsync(userId, slot, ev.Slot);
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data, error);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnRenamePreset(RenameVoiceProfilePresetEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var error = await RenamePresetForUserAsync(userId, ev.Slot, ev.Name);
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data, error);
        });
    }

    [SubscribeNetworkEvent]
    private async void OnDeletePreset(DeleteVoiceProfilePresetEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        await RunLockedAsync(session, async userId =>
        {
            var error = await DeletePresetForUserAsync(userId, ev.Slot);
            var data = await LoadAccountAsync(userId);
            await SendStateAsync(session, data, error);
        });
    }
}
