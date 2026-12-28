using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Corvax.TTS;
using Content.Server.Database;
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using HttpListener = SpaceWizards.HttpListener.HttpListener;
using HttpListenerContext = SpaceWizards.HttpListener.HttpListenerContext;
using HttpListenerRequest = SpaceWizards.HttpListener.HttpListenerRequest;
using DbProfile = Content.Server.Database.Profile;
using DbVoiceProfile = Content.Server.Database.VoiceProfile;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     Owns the SS14-side lifecycle of permanent character voices and the
///     internal recipe lookup used by TTS.  SS14 remains the only persistent
///     voice store; TTS only caches resolved recipes in memory.
/// </summary>
public sealed partial class VoiceProfileManager
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private TTSManager _tts = default!;

    private ISawmill _sawmill = default!;
    private readonly ConcurrentDictionary<NetUserId, SemaphoreSlim> _locks = new();
    private readonly object _listenerLock = new();
    private HttpListener? _listener;
    private CancellationTokenSource? _listenerCancel;
    private bool _initialized;

    public readonly record struct PersonalVoiceResult(
        VoiceProfilePersonalData Personal,
        string? PreviousVoiceId,
        bool Changed);

    public readonly record struct VoiceLookupResult(
        string VoiceId,
        VoiceProfileRecipeData Recipe);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
    };

    public void Initialize()
    {
        _sawmill = Logger.GetSawmill("tts.voice_profiles");
        _initialized = true;

        // One-time conversion of the legacy account draft model.  It is safe to
        // run repeatedly: every character that already has a permanent voice is
        // left untouched.
        try
        {
            var invalidated = Task.Run(() => _db.MigrateLegacyVoiceProfilesAsync())
                .GetAwaiter()
                .GetResult();
            foreach (var voiceId in invalidated)
                _ = _tts.InvalidateVoiceCacheAsync(voiceId);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Voice profile migration failed; the runtime ensure path will retry it per character: {e}");
        }

        _cfg.OnValueChanged(CCCVars.TTSEnabled, OnTtsEnabledChanged, true);
        _cfg.OnValueChanged(CCCVars.TTSLookupBind, _ => RestartLookupServer(), true);
        _cfg.OnValueChanged(CCCVars.TTSLookupPort, _ => RestartLookupServer(), true);
    }

    private SemaphoreSlim Lock(NetUserId userId)
        => _locks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));

    public async Task<VoiceProfilePersonalData?> GetPersonalAsync(
        NetUserId userId,
        int slot,
        CancellationToken cancel = default)
    {
        var profile = await _db.GetVoiceProfileForCharacterAsync(userId, slot, cancel);
        return profile == null || !VoiceProfileMapping.HasPersonalRecipe(profile)
            ? null
            : VoiceProfileMapping.ToPersonal(profile);
    }

    public async Task<string?> GetPersonalVoiceIdAsync(
        NetUserId userId,
        int slot,
        CancellationToken cancel = default)
    {
        var profile = await _db.GetVoiceProfileForCharacterAsync(userId, slot, cancel);
        return profile?.TTSProfile;
    }

    /// <summary>
    ///     Ensures a character has the one permanent voice.  Existing compatible
    ///     voices are preserved.  A missing voice is generated, and a character
    ///     whose sex no longer permits the voice gets a replacement.
    /// </summary>
    public async Task<PersonalVoiceResult?> EnsurePersonalVoiceAsync(
        NetUserId userId,
        int slot,
        bool forceRegenerate = false,
        CancellationToken cancel = default,
        string? requestedVoiceSex = null)
    {
        var gate = Lock(userId);
        await gate.WaitAsync(cancel);
        try
        {
            var profile = await _db.GetVoiceProfileForCharacterAsync(userId, slot, cancel);
            if (profile == null)
                return null;

            var sex = ParseSex(profile.Sex);
            if (requestedVoiceSex != null
                && !VoiceProfilePolicy.CanGenerateSex(sex, requestedVoiceSex))
            {
                return null;
            }

            if (requestedVoiceSex != null)
                forceRegenerate = true;

            var oldId = profile.TTSProfile;
            var hasRecipe = VoiceProfileMapping.HasPersonalRecipe(profile);
            var keepRecipe = !forceRegenerate
                             && hasRecipe
                             && VoiceProfilePolicy.CanGenerateSex(sex, profile.VoiceSex);

            if (keepRecipe
                && VoiceProfileIds.IsPersonal(oldId)
                && !string.IsNullOrWhiteSpace(profile.VoiceName))
            {
                return new PersonalVoiceResult(
                    VoiceProfileMapping.ToPersonal(profile),
                    null,
                    false);
            }

            var rng = new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
            VoiceProfileRecipeData recipe;
            string name;

            if (keepRecipe)
            {
                recipe = VoiceProfileMapping.ToRecipe(profile);
                name = profile.VoiceName;
                if (string.IsNullOrWhiteSpace(name))
                {
                    var used = await _db.GetUsedVoiceNamesAsync(userId, cancel);
                    name = VoiceProfileNameGenerator.Generate(rng, used);
                }
            }
            else
            {
                recipe = VoiceProfileRandomizer.RandomRecipe(requestedVoiceSex ?? RandomVoiceSex(sex, rng), rng);
                var used = await _db.GetUsedVoiceNamesAsync(userId, cancel);
                name = VoiceProfileNameGenerator.Generate(rng, used);
            }

            var newId = VoiceProfileIdGenerator.NewPersonalId();
            var now = DateTime.UtcNow;
            if (!await _db.UpdateCharacterVoiceAsync(profile.Id, newId, name, recipe, now, cancel))
                return null;

            if (!string.IsNullOrWhiteSpace(oldId) && !string.Equals(oldId, newId, StringComparison.Ordinal))
                await _tts.InvalidateVoiceCacheAsync(oldId);

            return new PersonalVoiceResult(
                new VoiceProfilePersonalData
                {
                    VoiceId = newId,
                    Name = name,
                    Recipe = recipe,
                },
                oldId,
                true);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    ///     Creates a brand-new permanent voice by copying a preset recipe.  The
    ///     preset row is not modified.
    /// </summary>
    public async Task<PersonalVoiceResult?> ReplacePersonalVoiceAsync(
        NetUserId userId,
        int slot,
        string name,
        VoiceProfileRecipeData recipe,
        CancellationToken cancel = default)
    {
        var gate = Lock(userId);
        await gate.WaitAsync(cancel);
        try
        {
            var profile = await _db.GetVoiceProfileForCharacterAsync(userId, slot, cancel);
            if (profile == null)
                return null;

            var oldId = profile.TTSProfile;
            var newId = VoiceProfileIdGenerator.NewPersonalId();
            var now = DateTime.UtcNow;
            var copy = VoiceProfileRecipeRules.Clone(recipe);
            if (!await _db.UpdateCharacterVoiceAsync(profile.Id, newId, name, copy, now, cancel))
                return null;

            if (!string.IsNullOrWhiteSpace(oldId) && !string.Equals(oldId, newId, StringComparison.Ordinal))
                await _tts.InvalidateVoiceCacheAsync(oldId);

            return new PersonalVoiceResult(
                new VoiceProfilePersonalData
                {
                    VoiceId = newId,
                    Name = name,
                    Recipe = copy,
                },
                oldId,
                true);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    ///     Sponsor fine-tuning changes the character's own recipe.  The voice id
    ///     stays stable but both the TTS recipe cache and the SS14 audio cache
    ///     are invalidated.
    /// </summary>
    public async Task<VoiceProfilePersonalData?> UpdatePersonalRecipeAsync(
        NetUserId userId,
        int slot,
        VoiceProfileRecipeData recipe,
        CancellationToken cancel = default)
    {
        if (!VoiceProfileRecipeRules.IsValid(recipe))
            return null;

        var gate = Lock(userId);
        await gate.WaitAsync(cancel);
        try
        {
            var profile = await _db.GetVoiceProfileForCharacterAsync(userId, slot, cancel);
            if (profile == null || string.IsNullOrWhiteSpace(profile.TTSProfile))
                return null;

            var copy = VoiceProfileRecipeRules.Clone(recipe);
            var name = profile.VoiceName;
            if (string.IsNullOrWhiteSpace(name))
            {
                var rng = new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
                var used = await _db.GetUsedVoiceNamesAsync(userId, cancel);
                name = VoiceProfileNameGenerator.Generate(rng, used);
            }

            if (!await _db.UpdateCharacterVoiceAsync(
                    profile.Id,
                    profile.TTSProfile,
                    name,
                    copy,
                    profile.VoiceCreatedAt ?? DateTime.UtcNow,
                    cancel))
            {
                return null;
            }

            await _tts.InvalidateVoiceCacheAsync(profile.TTSProfile);
            return new VoiceProfilePersonalData
            {
                VoiceId = profile.TTSProfile,
                Name = name,
                Recipe = copy,
            };
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    ///     Load-time safety net for characters created before the migration or
    ///     for the default profile created by a brand-new account.
    /// </summary>
    public async Task<PlayerPreferences> EnsurePreferencesAsync(
        NetUserId userId,
        PlayerPreferences preferences,
        CancellationToken cancel = default)
    {
        var changed = false;
        var characters = new Dictionary<int, HumanoidCharacterProfile>(preferences.Characters);
        foreach (var (slot, character) in preferences.Characters)
        {
            var result = await EnsurePersonalVoiceAsync(userId, slot, false, cancel);
            if (result == null)
                continue;

            if (string.Equals(character.TTSProfile, result.Value.Personal.VoiceId, StringComparison.Ordinal))
                continue;

            characters[slot] = character.WithTtsProfile(result.Value.Personal.VoiceId);
            changed = true;
        }

        return changed
            ? new PlayerPreferences(
                characters,
                preferences.SelectedCharacterIndex,
                preferences.AdminOOCColor,
                preferences.ConstructionFavorites)
            : preferences;
    }

    public async Task<VoiceLookupResult?> LookupVoiceAsync(
        string voiceId,
        CancellationToken cancel = default)
    {
        if (string.IsNullOrWhiteSpace(voiceId) || voiceId.Length > 128)
            return null;

        if (VoiceProfileIds.IsPersonal(voiceId))
        {
            var profile = await _db.GetVoiceProfileForVoiceIdAsync(voiceId, cancel);
            if (profile == null || !VoiceProfileMapping.HasPersonalRecipe(profile))
                return null;

            return new VoiceLookupResult(voiceId, VoiceProfileMapping.ToRecipe(profile));
        }

        if (VoiceProfileIds.IsPreset(voiceId))
        {
            var preset = await _db.GetActiveVoiceProfileAsync(voiceId, cancel);
            if (preset == null)
                return null;

            return new VoiceLookupResult(voiceId, VoiceProfileMapping.ToRecipe(preset));
        }

        return null;
    }

    public async Task InvalidateVoiceCacheAsync(string? voiceId)
    {
        if (string.IsNullOrWhiteSpace(voiceId))
            return;

        await _tts.InvalidateVoiceCacheAsync(voiceId);
    }

    private static Sex ParseSex(string? sex)
    {
        return Enum.TryParse<Sex>(sex, true, out var value) ? value : Sex.Male;
    }

    private static string RandomVoiceSex(Sex characterSex, Random rng)
    {
        return characterSex switch
        {
            Sex.Male => "Male",
            Sex.Female => "Female",
            _ => rng.Next(2) == 0 ? "Male" : "Female",
        };
    }

    private void OnTtsEnabledChanged(bool enabled)
    {
        RestartLookupServer();
    }

    private void RestartLookupServer()
    {
        lock (_listenerLock)
        {
            StopLookupServer();
            if (!_initialized || !_cfg.GetCVar(CCCVars.TTSEnabled))
                return;

            var bind = _cfg.GetCVar(CCCVars.TTSLookupBind);
            var port = _cfg.GetCVar(CCCVars.TTSLookupPort);
            if (string.IsNullOrWhiteSpace(bind) || port <= 0 || port > 65535)
            {
                _sawmill.Warning($"Internal voice lookup disabled: invalid address {bind}:{port}");
                return;
            }

            try
            {
                var listener = new HttpListener();
                listener.Prefixes.Add($"http://{bind}:{port}/");
                listener.Start();
                var cancel = new CancellationTokenSource();
                _listener = listener;
                _listenerCancel = cancel;
                _ = Task.Run(() => AcceptLoop(listener, cancel.Token));
                _sawmill.Info($"Internal voice lookup listening on http://{bind}:{port}");
            }
            catch (Exception e)
            {
                _sawmill.Error($"Unable to start internal voice lookup on {bind}:{port}: {e}");
            }
        }
    }

    private void StopLookupServer()
    {
        try
        {
            _listenerCancel?.Cancel();
            _listener?.Stop();
            _listener?.Close();
        }
        catch
        {
            // The listener may already be stopped.
        }
        finally
        {
            _listenerCancel?.Dispose();
            _listenerCancel = null;
            _listener = null;
        }
    }

    private async Task AcceptLoop(HttpListener listener, CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception) when (cancel.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                if (!cancel.IsCancellationRequested)
                    _sawmill.Error($"Internal voice lookup accept failed: {e}");
                return;
            }

            _ = Task.Run(() => HandleLookupAsync(context), CancellationToken.None);
        }
    }

    private async Task HandleLookupAsync(HttpListenerContext context)
    {
        try
        {
            if (!string.Equals(context.Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
            {
                await WriteJsonAsync(context, HttpStatusCode.MethodNotAllowed, new { error = "Method Not Allowed" });
                return;
            }

            if (!IsAuthorized(context.Request))
            {
                await WriteJsonAsync(context, HttpStatusCode.Unauthorized, new { error = "Unauthorized" });
                return;
            }

            var path = context.Request.Url?.AbsolutePath ?? string.Empty;
            const string prefix = "/internal/voices/";
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
            {
                await WriteJsonAsync(context, HttpStatusCode.NotFound, new { error = "Not Found" });
                return;
            }

            var rawId = path[prefix.Length..];
            if (rawId.Contains('/'))
            {
                await WriteJsonAsync(context, HttpStatusCode.NotFound, new { error = "Not Found" });
                return;
            }

            var voiceId = Uri.UnescapeDataString(rawId);
            if (!VoiceProfileIds.IsPersonal(voiceId) && !VoiceProfileIds.IsPreset(voiceId))
            {
                await WriteJsonAsync(context, HttpStatusCode.BadRequest, new { error = "Bad Request" });
                return;
            }

            var resolved = await LookupVoiceAsync(voiceId);
            if (resolved == null)
            {
                await WriteJsonAsync(context, HttpStatusCode.NotFound, new { error = "Not Found" });
                return;
            }

            var recipe = resolved.Value.Recipe;
            await WriteJsonAsync(context, HttpStatusCode.OK, new
            {
                voice_id = resolved.Value.VoiceId,
                recipe = new
                {
                    base_speaker = recipe.BaseSpeaker,
                    sex = recipe.Sex,
                    pitch_semitones = recipe.PitchSemitones,
                    tempo = recipe.Tempo,
                    warmth_db = recipe.WarmthDb,
                    brightness_db = recipe.BrightnessDb,
                    resonance_db = recipe.ResonanceDb,
                },
            });
        }
        catch (Exception e)
        {
            _sawmill.Error($"Internal voice lookup request failed: {e}");
            try
            {
                await WriteJsonAsync(context, HttpStatusCode.InternalServerError, new { error = "Internal Server Error" });
            }
            catch
            {
                // The connection may already be gone.
            }
        }
        finally
        {
            try
            {
                context.Response.Close();
            }
            catch
            {
                // Ignore closed connections.
            }
        }
    }

    private bool IsAuthorized(HttpListenerRequest request)
    {
        var expected = _cfg.GetCVar(CCCVars.TTSApiToken);
        if (string.IsNullOrWhiteSpace(expected))
            return false;

        var header = request.Headers["Authorization"] ?? string.Empty;
        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var supplied = header[prefix.Length..].Trim();
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        return expectedBytes.Length == suppliedBytes.Length
               && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }

    private static async Task WriteJsonAsync(HttpListenerContext context, HttpStatusCode status, object body)
    {
        var json = JsonSerializer.Serialize(body, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        context.Response.StatusCode = (int) status;
        context.Response.ContentType = "application/json";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes);
    }
}
