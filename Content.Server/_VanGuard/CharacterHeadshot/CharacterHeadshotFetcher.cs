using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.CharacterHeadshot;
using Robust.Shared.Configuration;
using Robust.Shared.Log;

namespace Content.Server._VanGuard.CharacterHeadshot;

/// <summary>
/// Safely downloads, validates and caches character headshots from an allowlisted URL.
/// </summary>
public sealed class CharacterHeadshotFetcher : IDisposable
{
    public const int MaxDownloadBytes = 5 * 1024 * 1024;
    private const int MaxConcurrentFetches = 2;
    private const int MaxCachedEntries = 64;
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(10);
    private static readonly string[] AllowedMediaTypes = ["image/jpeg", "image/png", "image/webp"];

    private readonly IConfigurationManager _configuration;
    private readonly ISawmill _sawmill;
    private readonly HttpClient _httpClient;
    private readonly SemaphoreSlim _fetchSlots = new(MaxConcurrentFetches, MaxConcurrentFetches);
    private readonly ConcurrentDictionary<string, Lazy<Task<CharacterHeadshotImageResult>>> _inFlight = new(StringComparer.Ordinal);
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, CacheEntry> _cache = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _cacheOrder = new();

    public CharacterHeadshotFetcher(IConfigurationManager configuration, ILogManager logManager)
    {
        _configuration = configuration;
        _sawmill = logManager.GetSawmill("vanguard.headshot");

        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            UseCookies = false,
            UseProxy = false,
            ConnectCallback = ConnectAsync,
        };

        _httpClient = new HttpClient(handler)
        {
            Timeout = FetchTimeout,
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("VanGuard/1.0 (character-headshots)");
    }

    public async Task<CharacterHeadshotImageResult> FetchAsync(
        string url,
        bool forceRefresh,
        CancellationToken cancellationToken = default)
    {
        if (!CharacterHeadshotUrl.TryNormalize(url, out var normalized))
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidUrl);

        var allowedHosts = CharacterHeadshotUrl.ParseAllowedHosts(
            _configuration.GetCVar(VGCCVars.CharacterHeadshotAllowedHosts));

        if (!CharacterHeadshotUrl.IsAllowedHost(normalized, allowedHosts))
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.HostNotAllowed);

        if (!forceRefresh && TryGetCached(normalized, out var cached))
            return cached;

        var lazy = _inFlight.GetOrAdd(
            normalized,
            key => new Lazy<Task<CharacterHeadshotImageResult>>(
                () => FetchAndCacheAsync(key),
                LazyThreadSafetyMode.ExecutionAndPublication));

        try
        {
            return await lazy.Value.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.FetchFailed);
        }
        finally
        {
            if (lazy.Value.IsCompleted)
                _inFlight.TryRemove(new KeyValuePair<string, Lazy<Task<CharacterHeadshotImageResult>>>(normalized, lazy));
        }
    }

    private async Task<CharacterHeadshotImageResult> FetchAndCacheAsync(string normalizedUrl)
    {
        await _fetchSlots.WaitAsync();
        try
        {
            var downloaded = await DownloadAsync(normalizedUrl);
            if (!downloaded.Success)
            {
                _sawmill.Debug($"Headshot download failed for {DescribeUrl(normalizedUrl)}: {downloaded.Error}");
                return downloaded;
            }

            var processed = await Task.Run(() => CharacterHeadshotImageProcessor.Process(downloaded.Image!));
            if (!processed.Success)
            {
                _sawmill.Debug($"Headshot image rejected for {DescribeUrl(normalizedUrl)}: {processed.Error}");
                return processed;
            }

            AddToCache(normalizedUrl, processed);
            return processed;
        }
        finally
        {
            _fetchSlots.Release();
        }
    }

    private async Task<CharacterHeadshotImageResult> DownloadAsync(string normalizedUrl)
    {
        try
        {
            using var timeout = new CancellationTokenSource(FetchTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(normalizedUrl));
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                _sawmill.Debug(
                    $"Headshot request for {DescribeUrl(normalizedUrl)} returned HTTP {(int) response.StatusCode}.");
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.FetchFailed);
            }

            if (response.Content.Headers.ContentEncoding.Count > 0)
            {
                _sawmill.Debug(
                    $"Headshot for {DescribeUrl(normalizedUrl)} used unsupported content encoding.");
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType == null || !AllowedMediaTypes.Contains(mediaType, StringComparer.OrdinalIgnoreCase))
            {
                _sawmill.Debug(
                    $"Headshot for {DescribeUrl(normalizedUrl)} returned unsupported content type '{mediaType ?? "(none)"}'.");
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);
            }

            if (response.Content.Headers.ContentLength > MaxDownloadBytes)
            {
                _sawmill.Debug(
                    $"Headshot for {DescribeUrl(normalizedUrl)} declared {response.Content.Headers.ContentLength} bytes.");
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.TooLarge);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];

            while (true)
            {
                var read = await stream.ReadAsync(chunk, timeout.Token);
                if (read == 0)
                    break;

                if (buffer.Length + read > MaxDownloadBytes)
                {
                    _sawmill.Debug(
                        $"Headshot for {DescribeUrl(normalizedUrl)} exceeded {MaxDownloadBytes} bytes while downloading.");
                    return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.TooLarge);
                }

                buffer.Write(chunk, 0, read);
            }

            return new CharacterHeadshotImageResult(
                buffer.ToArray(),
                string.Empty,
                CharacterHeadshotError.None);
        }
        catch (HttpRequestException e)
        {
            _sawmill.Debug($"Headshot request for {DescribeUrl(normalizedUrl)} failed: {e.Message}");
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.FetchFailed);
        }
        catch (OperationCanceledException)
        {
            _sawmill.Debug($"Headshot request for {DescribeUrl(normalizedUrl)} timed out.");
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.FetchFailed);
        }
        catch (IOException e)
        {
            _sawmill.Debug($"Headshot download for {DescribeUrl(normalizedUrl)} failed: {e.Message}");
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.FetchFailed);
        }
    }

    private bool TryGetCached(string normalizedUrl, out CharacterHeadshotImageResult result)
    {
        lock (_cacheLock)
        {
            if (!_cache.TryGetValue(normalizedUrl, out var entry))
            {
                result = default;
                return false;
            }

            _cacheOrder.Remove(entry.OrderNode);
            _cacheOrder.AddFirst(entry.OrderNode);
            result = entry.Result;
            return true;
        }
    }

    private void AddToCache(string normalizedUrl, CharacterHeadshotImageResult result)
    {
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(normalizedUrl, out var existing))
            {
                existing.Result = result;
                _cacheOrder.Remove(existing.OrderNode);
                _cacheOrder.AddFirst(existing.OrderNode);
            }
            else
            {
                var node = new LinkedListNode<string>(normalizedUrl);
                _cacheOrder.AddFirst(node);
                _cache[normalizedUrl] = new CacheEntry(result, node);
            }

            while (_cache.Count > MaxCachedEntries && _cacheOrder.Last != null)
            {
                var last = _cacheOrder.Last;
                _cacheOrder.RemoveLast();
                _cache.Remove(last.Value);
            }
        }
    }

    private static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var port = context.DnsEndPoint.Port;
        var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);

        foreach (var address in addresses)
        {
            if (!IsPublicAddress(address))
                continue;

            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
            };

            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
            }
        }

        throw new HttpRequestException($"No public address available for {host}.");
    }

    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address))
            return false;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            if (bytes[0] == 0)
                return false;
            if (bytes[0] == 10)
                return false;
            if (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
                return false;
            if (bytes[0] == 127)
                return false;
            if (bytes[0] == 169 && bytes[1] == 254)
                return false;
            if (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                return false;
            if (bytes[0] == 192 && bytes[1] == 168)
                return false;
            if (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 0)
                return false;
            if (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 2)
                return false;
            if (bytes[0] == 198 && bytes[1] is 18 or 19)
                return false;
            if (bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100)
                return false;
            if (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113)
                return false;
            if (bytes[0] >= 224)
                return false;

            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6Any) ||
                address.Equals(IPAddress.IPv6Loopback) ||
                address.Equals(IPAddress.IPv6None))
            {
                return false;
            }

            if (address.IsIPv6LinkLocal ||
                address.IsIPv6SiteLocal ||
                address.IsIPv6Multicast ||
                address.IsIPv6Teredo)
            {
                return false;
            }

            var bytes = address.GetAddressBytes();
            if ((bytes[0] & 0xfe) == 0xfc)
                return false;
            if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8)
                return false;

            return true;
        }

        return false;
    }

    private static string DescribeUrl(string url)
    {
        try
        {
            return new Uri(url).IdnHost;
        }
        catch (Exception)
        {
            return "invalid-url";
        }
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _fetchSlots.Dispose();
        lock (_cacheLock)
        {
            _cache.Clear();
            _cacheOrder.Clear();
        }
    }

    private sealed class CacheEntry(CharacterHeadshotImageResult result, LinkedListNode<string> orderNode)
    {
        public CharacterHeadshotImageResult Result { get; set; } = result;
        public LinkedListNode<string> OrderNode { get; } = orderNode;
    }
}
