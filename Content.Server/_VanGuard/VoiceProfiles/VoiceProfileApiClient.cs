using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Corvax.CCCVars;
using Content.Shared._VanGuard.VoiceProfiles;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Log;

namespace Content.Server._VanGuard.VoiceProfiles;

/// <summary>
///     Server-to-server client for the internal TTS voice profile API.
///     The token stays in a confidential CVar and never reaches the client.
/// </summary>
public sealed partial class VoiceProfileApiClient
{
    private readonly HttpClient _http = new();
    [Dependency] private IConfigurationManager _cfg = default!;
    private readonly ISawmill _sawmill = Logger.GetSawmill("tts.voice_profiles");

    /// <summary>
    ///     Last processing pipeline version reported by TTS.  It is part of the
    ///     SS14 audio cache key so a renderer upgrade cannot reuse old audio.
    /// </summary>
    public int PipelineVersion { get; private set; } = 1;

    public void ObservePipelineVersion(int version)
    {
        if (version > 0)
            PipelineVersion = version;
    }

    private Uri Endpoint(string relative)
    {
        var raw = _cfg.GetCVar(CCCVars.TTSApiUrl);
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException("TTS API URL is not configured");

        var value = raw.TrimEnd('/');
        if (value.EndsWith("/tts", StringComparison.OrdinalIgnoreCase))
            value = value[..^4];

        return new Uri($"{value}/api/v1/{relative.TrimStart('/')}");
    }

    private HttpRequestMessage Request(HttpMethod method, string relative, object? body = null)
    {
        var request = new HttpRequestMessage(method, Endpoint(relative));
        var token = _cfg.GetCVar(CCCVars.TTSApiToken);
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (body != null)
            request.Content = JsonContent.Create(body);

        return request;
    }

    private async Task<VoiceProfileApiResult<T>> SendAsync<T>(
        HttpMethod method,
        string relative,
        object? body = null,
        CancellationToken cancel = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _cfg.GetCVar(CCCVars.TTSApiTimeout))));
            using var request = Request(method, relative, body);
            using var response = await _http.SendAsync(request, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.Gone)
                return new VoiceProfileApiResult<T> { Status = VoiceProfileApiStatus.NotFound, StatusCode = (int)response.StatusCode };

            if (response.StatusCode == HttpStatusCode.Forbidden)
                return new VoiceProfileApiResult<T> { Status = VoiceProfileApiStatus.Forbidden, StatusCode = (int)response.StatusCode };

            if (!response.IsSuccessStatusCode)
            {
                _sawmill.Warning($"Voice profile API returned {response.StatusCode} for {relative}");
                return new VoiceProfileApiResult<T> { Status = VoiceProfileApiStatus.Unavailable, StatusCode = (int)response.StatusCode };
            }

            if (response.StatusCode == HttpStatusCode.NoContent)
                return new VoiceProfileApiResult<T> { Status = VoiceProfileApiStatus.Ok, Value = default, StatusCode = 204 };

            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken: timeout.Token);
            return new VoiceProfileApiResult<T>{ Status = VoiceProfileApiStatus.Ok, Value = value, StatusCode = (int)response.StatusCode };
        }
        catch (OperationCanceledException)
        {
            _sawmill.Warning($"Voice profile API request timed out: {relative}");
            return new VoiceProfileApiResult<T> { Status = VoiceProfileApiStatus.Unavailable, StatusCode = 408 };
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Voice profile API request failed: {relative}\n{e}");
            return new VoiceProfileApiResult<T> { Status = VoiceProfileApiStatus.Unavailable, StatusCode = 0 };
        }
    }

    private void ObservePipeline(VoiceProfileApiProfile? profile)
    {
        if (profile?.PipelineVersion > 0)
            PipelineVersion = profile.PipelineVersion;
    }

    public async Task<VoiceProfileApiResult<VoiceProfileApiResponse>> RandomDraftAsync(
        string owner,
        string sex,
        string? sourceVoiceId,
        CancellationToken cancel = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["sex"] = sex,
        };
        if (!string.IsNullOrWhiteSpace(sourceVoiceId))
            body["source_voice_id"] = sourceVoiceId;

        var result = await SendAsync<VoiceProfileApiResponse>(HttpMethod.Post, "drafts/random", body, cancel);
        ObservePipeline(result.Value?.Profile);
        return result;
    }

    public Task<VoiceProfileApiResult<VoiceProfileApiResponse>> ConfigureDraftAsync(
        string owner,
        string draftId,
        VoiceProfileRecipeData recipe,
        CancellationToken cancel = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["recipe"] = new Dictionary<string, object>
            {
                ["base_speaker"] = recipe.BaseSpeaker,
                ["sex"] = recipe.Sex,
                ["pitch_semitones"] = recipe.PitchSemitones,
                ["tempo"] = recipe.Tempo,
                ["warmth_db"] = recipe.WarmthDb,
                ["brightness_db"] = recipe.BrightnessDb,
                ["resonance_db"] = recipe.ResonanceDb,
            },
        };
        return SendAndObserveAsync(HttpMethod.Post, $"drafts/{Uri.EscapeDataString(draftId)}/configure", body, cancel);
    }

    public Task<VoiceProfileApiResult<VoiceProfileApiResponse>> SaveDraftAsync(
        string owner,
        string draftId,
        string name,
        CancellationToken cancel = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["draft_id"] = draftId,
            ["name"] = name,
        };
        return SendAndObserveAsync(HttpMethod.Post, "profiles", body, cancel);
    }

    private async Task<VoiceProfileApiResult<VoiceProfileApiResponse>> SendAndObserveAsync(
        HttpMethod method,
        string relative,
        object? body,
        CancellationToken cancel)
    {
        var result = await SendAsync<VoiceProfileApiResponse>(method, relative, body, cancel);
        ObservePipeline(result.Value?.Profile);
        return result;
    }

    public Task<VoiceProfileApiResult<VoiceProfileApiResponse>> RenameProfileAsync(
        string owner,
        string voiceId,
        string name,
        CancellationToken cancel = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
        };
        return SendAndObserveAsync(HttpMethod.Patch, $"profiles/{Uri.EscapeDataString(voiceId)}", body, cancel);
    }

    public Task<VoiceProfileApiResult<VoiceProfileApiResponse>> GetProfileAsync(
        string voiceId,
        CancellationToken cancel = default)
    {
        return SendAndObserveAsync(HttpMethod.Get, $"profiles/{Uri.EscapeDataString(voiceId)}", null, cancel);
    }

    public Task<VoiceProfileApiResult<object>> DeleteProfileAsync(
        string owner,
        string voiceId,
        CancellationToken cancel = default)
    {
        var body = new Dictionary<string, object?> { ["owner"] = owner };
        return SendAsync<object>(HttpMethod.Delete, $"profiles/{Uri.EscapeDataString(voiceId)}", body, cancel);
    }

    public async Task RefreshMetaAsync(CancellationToken cancel = default)
    {
        if (string.IsNullOrWhiteSpace(_cfg.GetCVar(CCCVars.TTSApiUrl)))
            return;

        var result = await SendAsync<MetaResponse>(HttpMethod.Get, "meta", null, cancel);
        if (result.Status == VoiceProfileApiStatus.Ok && result.Value?.PipelineVersion > 0)
            PipelineVersion = result.Value.PipelineVersion;
    }

    private sealed class MetaResponse
    {
        [JsonPropertyName("pipeline_version")]
        public int PipelineVersion { get; set; }
    }
}

public sealed class VoiceProfileApiResponse
{
    [JsonPropertyName("profile")]
    public VoiceProfileApiProfile? Profile { get; set; }
}

public sealed class VoiceProfileApiProfile
{
    [JsonPropertyName("voice_id")]
    public string VoiceId { get; set; } = string.Empty;

    [JsonPropertyName("owner")]
    public string Owner { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("sex")]
    public string Sex { get; set; } = string.Empty;

    [JsonPropertyName("recipe")]
    public VoiceProfileApiRecipe Recipe { get; set; } = new();

    [JsonPropertyName("pipeline_version")]
    public int PipelineVersion { get; set; }

    [JsonPropertyName("draft")]
    public bool Draft { get; set; }

    [JsonPropertyName("created_at")]
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("expires_at")]
    public string? ExpiresAt { get; set; }
}

public sealed class VoiceProfileApiRecipe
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
