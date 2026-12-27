// VG-Tweak Start: voice profiles
using System.Collections.Generic;
using System.Globalization;
// VG-Tweak End
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
// VG-Tweak Start: voice profiles
// VG-Tweak End
using Content.Shared._VanGuard.VoiceProfiles;
using Content.Shared.Corvax.CCCVars;
using Prometheus;
using Robust.Shared.Configuration;

namespace Content.Server.Corvax.TTS;

// ReSharper disable once InconsistentNaming
public sealed partial class TTSManager
{
    private static readonly Histogram RequestTimings = Metrics.CreateHistogram(
        "tts_req_timings",
        "Timings of TTS API requests",
        new HistogramConfiguration()
        {
            LabelNames = new[] { "type" },
            Buckets = Histogram.ExponentialBuckets(.1, 1.5, 10),
        });

    private static readonly Counter WantedCount = Metrics.CreateCounter(
        "tts_wanted_count",
        "Amount of wanted TTS audio.");

    private static readonly Counter ReusedCount = Metrics.CreateCounter(
        "tts_reused_count",
        "Amount of reused TTS audio from cache.");

    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly HttpClient _httpClient = new();

    private ISawmill _sawmill = default!;
    private readonly Dictionary<string, byte[]> _cache = new();
    private readonly List<string> _cacheKeysSeq = new();
    // VG-Tweak Start: async continuations must not race
    private readonly object _cacheLock = new();
    // VG-Tweak End
    private int _maxCachedCount = 200;
    private string _apiUrl = string.Empty;
    private string _apiToken = string.Empty;
    // VG-Tweak Start: renderer version reported by TTS
    private int _pipelineVersion = 1;
    // VG-Tweak End

    public void Initialize()
    {
        _sawmill = Logger.GetSawmill("tts");
        _cfg.OnValueChanged(CCCVars.TTSMaxCache, val =>
        {
            _maxCachedCount = val;
            ResetCache();
        }, true);
        _cfg.OnValueChanged(CCCVars.TTSApiUrl, v => _apiUrl = v, true);
        _cfg.OnValueChanged(CCCVars.TTSApiToken, v => _apiToken = v, true);
    }

    /// <summary>
    /// Generates audio with passed text by API.
    /// </summary>
    /// <param name="speaker">Legacy prototype speaker and, for profiles, fallback speaker.</param>
    /// <param name="text">SSML formatted text.</param>
    /// <param name="effect">Comma-separated gameplay/context effects.</param>
    /// <param name="voiceId">Optional immutable VanGuard voice profile id.</param>
    /// <returns>OGG audio bytes or null if failed.</returns>
    // VG-Tweak Start
    public async Task<byte[]?> ConvertTextToSpeech(
        string speaker,
        string text,
        string effect = "",
        string? voiceId = null,
        VoiceProfileRecipeData? recipe = null)
    // VG-Tweak End
    // public async Task<byte[]?> ConvertTextToSpeech(string speaker, string text) // VG-Tweak
    {
        WantedCount.Inc();

        // VG-Tweak Start
        var cacheKey = GenerateCacheKey(voiceId, speaker, text, effect, recipe);
        // VG-Tweak End
        // var cacheKey = GenerateCacheKey(speaker, text); // VG-Tweak
        if (TryGetCached(cacheKey, out var data))
        {
            ReusedCount.Inc();
            _sawmill.Verbose($"Use cached sound for '{text}' speech by '{voiceId ?? speaker}'");
            return data;
        }

        _sawmill.Verbose($"Generate new audio for '{text}' speech by '{voiceId ?? speaker}'");

        var body = new GenerateVoiceRequest
        {
            ApiToken = _apiToken,
            Text = text,
            // VG-Tweak Start
            Speaker = recipe is null ? speaker : null,
            VoiceId = voiceId,
            Recipe = recipe is null ? null : ToRequestRecipe(recipe),
            Effect = effect,
            ContextEffects = SplitEffects(effect),
            // VG-Tweak End
        };

        var reqTime = DateTime.UtcNow;
        try
        {
            using var cts = new CancellationTokenSource(
                TimeSpan.FromSeconds(_cfg.GetCVar(CCCVars.TTSApiTimeout)));

            var result = await RequestAudioAsync(body, cts.Token);

            // VG-Tweak Start: a renderer 404/410 must not mute the character.
            // Retry once with the legacy fallback speaker.
            if (recipe != null
                && (result.StatusCode == HttpStatusCode.NotFound || result.StatusCode == HttpStatusCode.Gone))
            {
                _sawmill.Warning("Voice profile {VoiceId} was not found; falling back to '{Speaker}'", voiceId, speaker);
                var fallback = new GenerateVoiceRequest
                {
                    ApiToken = _apiToken,
                    Text = text,
                    Speaker = speaker,
                    VoiceId = null,
                    Recipe = null,
                    Effect = effect,
                    ContextEffects = SplitEffects(effect),
                };
                result = await RequestAudioAsync(fallback, cts.Token);
            }
            // VG-Tweak End

            if (result.Audio is null)
            {
                if (result.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    _sawmill.Warning("TTS request was rate limited");
                    return null;
                }

                _sawmill.Error($"TTS request returned bad status code: {result.StatusCode}");
                return null;
            }

            // VG-Tweak Start: the server reports the renderer version.  It is
            // part of the key, so an upgrade cannot serve cached old audio.
            if (result.PipelineVersion is > 0)
                _pipelineVersion = result.PipelineVersion.Value;
            cacheKey = GenerateCacheKey(voiceId, speaker, text, effect, recipe);
            // VG-Tweak End

            AddCached(cacheKey, result.Audio);

            _sawmill.Debug($"Generated new audio for '{text}' speech by '{voiceId ?? speaker}' ({result.Audio.Length} bytes)");
            RequestTimings.WithLabels("Success").Observe((DateTime.UtcNow - reqTime).TotalSeconds);
            return result.Audio;
        }
        catch (TaskCanceledException)
        {
            RequestTimings.WithLabels("Timeout").Observe((DateTime.UtcNow - reqTime).TotalSeconds);
            _sawmill.Error($"Timeout of request generation new audio for '{text}' speech by '{voiceId ?? speaker}'");
            return null;
        }
        catch (Exception e)
        {
            RequestTimings.WithLabels("Error").Observe((DateTime.UtcNow - reqTime).TotalSeconds);
            _sawmill.Error($"Failed of request generation new sound for '{text}' speech by '{voiceId ?? speaker}'\n{e}");
            return null;
        }
    }

    // VG-Tweak Start: isolated request helper for profile voice ids
    private async Task<AudioRequestResult> RequestAudioAsync(
        GenerateVoiceRequest body,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync(_apiUrl, body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _sawmill.Warning($"TTS API returned {response.StatusCode} for '{body.Speaker ?? body.VoiceId}': {errorBody}");
            return new AudioRequestResult(null, response.StatusCode, null);
        }

        var json = await response.Content.ReadFromJsonAsync<GenerateVoiceResponse>(cancellationToken: cancellationToken);
        if (json.Results == null || json.Results.Count == 0)
        {
            _sawmill.Error($"TTS API returned empty results for '{body.Text}'");
            return new AudioRequestResult(null, response.StatusCode, null);
        }

        var firstResult = json.Results[0];
        if (string.IsNullOrEmpty(firstResult.Audio))
        {
            _sawmill.Error($"TTS API returned empty audio data for '{body.Text}'");
            return new AudioRequestResult(null, response.StatusCode, null);
        }

        int? pipelineVersion = null;
        if (response.Headers.TryGetValues("X-VG-Pipeline-Version", out var versions)
            && int.TryParse(versions.FirstOrDefault(), out var parsed))
        {
            pipelineVersion = parsed;
        }

        return new AudioRequestResult(
            Convert.FromBase64String(firstResult.Audio),
            response.StatusCode,
            pipelineVersion);
    }
    // VG-Tweak End

    // VG-Tweak Start: synchronized cache access
    private bool TryGetCached(string key, out byte[] data)
    {
        lock (_cacheLock)
        {
            return _cache.TryGetValue(key, out data!);
        }
    }

    private void AddCached(string key, byte[] data)
    {
        lock (_cacheLock)
        {
            if (_cache.ContainsKey(key))
                return;

            _cache.Add(key, data);
            _cacheKeysSeq.Add(key);
            while (_cache.Count > _maxCachedCount && _cacheKeysSeq.Count > 0)
            {
                var firstKey = _cacheKeysSeq[0];
                _cache.Remove(firstKey);
                _cacheKeysSeq.RemoveAt(0);
            }
        }
    }
    // VG-Tweak End

    // VG-Tweak Start: recipe identity for cache keys and request payloads
    private static string RecipeFingerprint(VoiceProfileRecipeData recipe)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{recipe.BaseSpeaker}|{recipe.Sex}|{recipe.PitchSemitones:0.##}|{recipe.Tempo:0.##}|{recipe.WarmthDb:0.##}|{recipe.BrightnessDb:0.##}|{recipe.ResonanceDb:0.##}");
    }

    private static TtsVoiceRecipeRequest ToRequestRecipe(VoiceProfileRecipeData recipe)
    {
        return new TtsVoiceRecipeRequest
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
    // VG-Tweak End

    // VG-Tweak Start: split legacy comma effects into context effects
    private static string[] SplitEffects(string effect)
    {
        return effect
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToArray();
    }
    // VG-Tweak End

    public void ResetCache()
    {
        // VG-Tweak Start: synchronized cache access
        lock (_cacheLock)
        {
            _cache.Clear();
            _cacheKeysSeq.Clear();
        }
        // VG-Tweak End
    }

    // VG-Tweak Start
    private string GenerateCacheKey(
        string? voiceId,
        string speaker,
        string text,
        string effect = "",
        VoiceProfileRecipeData? recipe = null)
    // VG-Tweak End
    // private string GenerateCacheKey(string speaker, string text) // VG-Tweak
    {
        // VG-Tweak Start: voice_id is part of the key, and so is the renderer
        // pipeline version reported by TTS.
        var identity = voiceId ?? speaker;
        if (recipe != null)
            identity += "/" + RecipeFingerprint(recipe);
        var rawKey = $"{identity}/{effect}/{_pipelineVersion}/{text.ToLowerInvariant()}";
        // VG-Tweak End
        // var rawKey = $"{speaker}/{text.ToLowerInvariant()}"; // VG-Tweak
        if (rawKey.Length <= 32)
            return rawKey;

        var bytes = System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(rawKey));
        return Convert.ToHexString(bytes);
    }

    // VG-Tweak Start: profile synthesis response metadata
    private readonly record struct AudioRequestResult(
        byte[]? Audio,
        HttpStatusCode StatusCode,
        int? PipelineVersion);
    // VG-Tweak End

    private struct GenerateVoiceRequest
    {
        public GenerateVoiceRequest()
        {
        }

        [JsonPropertyName("api_token")]
        public string ApiToken { get; set; } = "";

        [JsonPropertyName("text")]
        public string Text { get; set; } = "";

        // VG-Tweak Start: nullable speaker, immutable voice id, recipe and context effects
        [JsonPropertyName("speaker")]
        public string? Speaker { get; set; } = "";

        [JsonPropertyName("voice_id")]
        public string? VoiceId { get; set; }

        [JsonPropertyName("recipe")]
        public TtsVoiceRecipeRequest? Recipe { get; set; }

        [JsonPropertyName("effect")]
        public string Effect { get; set; } = "";

        [JsonPropertyName("context_effects")]
        public string[] ContextEffects { get; set; } = [];
        // VG-Tweak End

        [JsonPropertyName("ssml")]
        public bool SSML { get; private set; } = true;

        [JsonPropertyName("word_ts")]
        public bool WordTS { get; private set; } = false;

        [JsonPropertyName("put_accent")]
        public bool PutAccent { get; private set; } = true;

        [JsonPropertyName("put_yo")]
        public bool PutYo { get; private set; } = false;

        [JsonPropertyName("sample_rate")]
        public int SampleRate { get; private set; } = 24000;

        [JsonPropertyName("format")]
        public string Format { get; private set; } = "ogg";
    }

    // VG-Tweak Start: explicit recipe payload; TTS does not resolve voice ids
    private sealed class TtsVoiceRecipeRequest
    {
        [JsonPropertyName("base_speaker")]
        public string BaseSpeaker { get; set; } = string.Empty;

        [JsonPropertyName("sex")]
        public string Sex { get; set; } = string.Empty;

        [JsonPropertyName("pitch_semitones")]
        public float PitchSemitones { get; set; }

        [JsonPropertyName("tempo")]
        public float Tempo { get; set; } = 1f;

        [JsonPropertyName("warmth_db")]
        public float WarmthDb { get; set; }

        [JsonPropertyName("brightness_db")]
        public float BrightnessDb { get; set; }

        [JsonPropertyName("resonance_db")]
        public float ResonanceDb { get; set; }
    }
    // VG-Tweak End

    private struct GenerateVoiceResponse
    {
        [JsonPropertyName("results")]
        public List<VoiceResult> Results { get; set; }

        [JsonPropertyName("original_sha1")]
        public string Hash { get; set; }
    }

    private struct VoiceResult
    {
        [JsonPropertyName("audio")]
        public string Audio { get; set; }
    }
}
