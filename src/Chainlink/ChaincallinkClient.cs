using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace PiApps.Chainlink
{
    /// <summary>
    /// Price feed data structure from Chainlink oracle
    /// </summary>
    public class PriceFeedData
    {
        public string Pair { get; set; }
        public decimal Rate { get; set; }
        public DateTime Timestamp { get; set; }
        public string Source { get; set; }
        public decimal Confidence { get; set; } // 0-1
        public int Nodes { get; set; }
        public int Decimals { get; set; }
    }

    /// <summary>
    /// Keeper job information for automation tracking
    /// </summary>
    public class KeeperJob
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ContractAddress { get; set; }
        public string FunctionSelector { get; set; }
        public JobStatus Status { get; set; }
        public int RepeatIntervalSeconds { get; set; }
        public DateTime NextExecution { get; set; }
        public DateTime? LastExecution { get; set; }
        public int ExecutionCount { get; set; }
        public int SuccessCount { get; set; }
        public string LastError { get; set; }

        public decimal GetSuccessRate() => ExecutionCount > 0 
            ? (decimal)SuccessCount / ExecutionCount * 100 
            : 0;
    }

    /// <summary>
    /// VRF request structure
    /// </summary>
    public class VRFRequest
    {
        public string JobId { get; set; }
        public string Seed { get; set; }
        public uint Nonce { get; set; }
        public string CallbackAddress { get; set; }
    }

    /// <summary>
    /// CCIP cross-chain message
    /// </summary>
    public class CCIPMessage
    {
        public string SourceChain { get; set; }
        public string DestinationChain { get; set; }
        public string Receiver { get; set; }
        public JsonElement Data { get; set; }
        public List<TokenTransfer> Tokens { get; set; }
    }

    /// <summary>
    /// Token transfer for CCIP
    /// </summary>
    public class TokenTransfer
    {
        public string Token { get; set; }
        public string Amount { get; set; } // BigInteger as string
    }

    /// <summary>
    /// CCIP message status
    /// </summary>
    public class CCIPMessageStatus
    {
        public string MessageId { get; set; }
        public MessageState Status { get; set; }
        public string SourceChain { get; set; }
        public string DestinationChain { get; set; }
        public int? Confirmations { get; set; }
    }

    /// <summary>
    /// Chainlink network health status
    /// </summary>
    public class HealthStatus
    {
        public NetworkStatus Status { get; set; }
        public int ActiveNodes { get; set; }
        public int TotalNodes { get; set; }
        public decimal Uptime { get; set; } // 0-1
        public int FeedsCount { get; set; }
        public double AverageLatencyMs { get; set; }
    }

    public enum JobStatus
    {
        Pending,
        Active,
        Paused,
        Completed,
        Failed
    }

    public enum MessageState
    {
        Pending,
        Confirmed,
        Executed,
        Failed
    }

    public enum NetworkStatus
    {
        Healthy,
        Degraded,
        Offline
    }

    /// <summary>
    /// Chainlink client for Pi SDK .NET
    /// </summary>
    public class ChaincallinkClient : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly string _apiKey;
        private readonly string _baseUrl;
        private readonly Dictionary<string, (DateTime ExpiresAt, object Data)> _cache;
        private int _cacheDurationSeconds;

        public ChaincallinkClient(string apiKey, string baseUrl = null, int cacheDurationSeconds = 300)
        {
            _apiKey = apiKey ?? throw new ArgumentNullException(nameof(apiKey));
            _baseUrl = baseUrl ?? "https://api.chain.link";
            _cacheDurationSeconds = cacheDurationSeconds;
            _cache = new Dictionary<string, (DateTime, object)>();

            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("X-API-Key", _apiKey);
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "PiApps-Chainlink-Client/1.0");
        }

        /// <summary>
        /// Get single price from Chainlink Price Feed
        /// </summary>
        public async Task<PriceFeedData> GetPriceAsync(string pair)
        {
            var cacheKey = $"price:{pair}";
            if (TryGetCached<PriceFeedData>(cacheKey, out var cached))
                return cached;

            var response = await _httpClient.GetAsync($"{_baseUrl}/price-feeds/{pair}");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize<PriceFeedData>(json);

            SetCached(cacheKey, data);
            return data;
        }

        /// <summary>
        /// Get multiple prices in batch
        /// </summary>
        public async Task<Dictionary<string, PriceFeedData>> GetPricesAsync(List<string> pairs)
        {
            var cacheKey = $"prices:{string.Join(",", pairs)}";
            if (TryGetCached<Dictionary<string, PriceFeedData>>(cacheKey, out var cached))
                return cached;

            var content = new StringContent(
                JsonSerializer.Serialize(new { pairs }),
                System.Text.Encoding.UTF8,
                "application/json"
            );

            var response = await _httpClient.PostAsync($"{_baseUrl}/price-feeds/batch", content);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize<Dictionary<string, PriceFeedData>>(json);

            SetCached(cacheKey, data);
            return data;
        }

        /// <summary>
        /// Request VRF (Verifiable Random Function)
        /// </summary>
        public async Task<VRFRequest> RequestVRFAsync(string jobId, string seed, uint nonce)
        {
            var content = new StringContent(
                JsonSerializer.Serialize(new { jobId, seed, nonce }),
                System.Text.Encoding.UTF8,
                "application/json"
            );

            var response = await _httpClient.PostAsync($"{_baseUrl}/vrf/request", content);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<VRFRequest>(json);
        }

        /// <summary>
        /// Get keeper job status
        /// </summary>
        public async Task<KeeperJob> GetKeeperJobAsync(string jobId)
        {
            var cacheKey = $"keeper:{jobId}";
            if (TryGetCached<KeeperJob>(cacheKey, out var cached))
                return cached;

            var response = await _httpClient.GetAsync($"{_baseUrl}/keepers/{jobId}");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize<KeeperJob>(json);

            SetCached(cacheKey, data);
            return data;
        }

        /// <summary>
        /// List all keeper jobs
        /// </summary>
        public async Task<List<KeeperJob>> ListKeeperJobsAsync(string status = null)
        {
            var url = status != null 
                ? $"{_baseUrl}/keepers?status={status}"
                : $"{_baseUrl}/keepers";

            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<List<KeeperJob>>(json);
        }

        /// <summary>
        /// Execute keeper job immediately
        /// </summary>
        public async Task<(bool Success, string TxHash)> ExecuteKeeperJobAsync(string jobId)
        {
            InvalidateCache($"keeper:{jobId}");

            var response = await _httpClient.PostAsync(
                $"{_baseUrl}/keepers/{jobId}/execute",
                new StringContent("", System.Text.Encoding.UTF8, "application/json")
            );

            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<JsonElement>(json);

            return (
                result.TryGetProperty("success", out var success) && success.GetBoolean(),
                result.TryGetProperty("txHash", out var txHash) ? txHash.GetString() : null
            );
        }

        /// <summary>
        /// Send CCIP cross-chain message
        /// </summary>
        public async Task<string> SendCCIPMessageAsync(CCIPMessage message)
        {
            var content = new StringContent(
                JsonSerializer.Serialize(message),
                System.Text.Encoding.UTF8,
                "application/json"
            );

            var response = await _httpClient.PostAsync($"{_baseUrl}/ccip/send", content);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<JsonElement>(json);

            return result.TryGetProperty("messageId", out var messageId) 
                ? messageId.GetString() 
                : null;
        }

        /// <summary>
        /// Get CCIP message status
        /// </summary>
        public async Task<CCIPMessageStatus> GetCCIPMessageStatusAsync(string messageId)
        {
            var cacheKey = $"ccip:{messageId}";
            if (TryGetCached<CCIPMessageStatus>(cacheKey, out var cached))
                return cached;

            var response = await _httpClient.GetAsync($"{_baseUrl}/ccip/{messageId}");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize<CCIPMessageStatus>(json);

            SetCached(cacheKey, data);
            return data;
        }

        /// <summary>
        /// Get Chainlink network health
        /// </summary>
        public async Task<HealthStatus> GetHealthStatusAsync()
        {
            var cacheKey = "health";
            if (TryGetCached<HealthStatus>(cacheKey, out var cached))
                return cached;

            var response = await _httpClient.GetAsync($"{_baseUrl}/health");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize<HealthStatus>(json);

            SetCached(cacheKey, data);
            return data;
        }

        /// <summary>
        /// Clear all cached data
        /// </summary>
        public void ClearCache()
        {
            _cache.Clear();
        }

        /// <summary>
        /// Set cache duration
        /// </summary>
        public void SetCacheDuration(int seconds)
        {
            _cacheDurationSeconds = seconds;
        }

        /// <summary>
        /// Check if cache entry exists and is valid
        /// </summary>
        private bool TryGetCached<T>(string key, out T value)
        {
            value = default;

            if (!_cache.TryGetValue(key, out var entry))
                return false;

            if (DateTime.UtcNow > entry.ExpiresAt)
            {
                _cache.Remove(key);
                return false;
            }

            value = (T)entry.Data;
            return true;
        }

        /// <summary>
        /// Set cache entry
        /// </summary>
        private void SetCached(string key, object data)
        {
            var expiresAt = DateTime.UtcNow.AddSeconds(_cacheDurationSeconds);
            _cache[key] = (expiresAt, data);
        }

        /// <summary>
        /// Invalidate cache entry
        /// </summary>
        private void InvalidateCache(string key)
        {
            if (_cache.ContainsKey(key))
                _cache.Remove(key);
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }

    /// <summary>
    /// Factory for creating client instances
    /// </summary>
    public static class ChaincallinkClientFactory
    {
        /// <summary>
        /// Create client from environment variables
        /// </summary>
        public static ChaincallinkClient CreateFromEnvironment(int cacheDurationSeconds = 300)
        {
            var apiKey = Environment.GetEnvironmentVariable("CHAINLINK_API_KEY");
            if (string.IsNullOrEmpty(apiKey))
                throw new InvalidOperationException("CHAINLINK_API_KEY environment variable not set");

            var baseUrl = Environment.GetEnvironmentVariable("CHAINLINK_BASE_URL") 
                ?? "https://api.chain.link";

            return new ChaincallinkClient(apiKey, baseUrl, cacheDurationSeconds);
        }
    }
}
