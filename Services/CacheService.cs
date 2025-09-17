using Microsoft.Extensions.Options;
using SKF.Functions.Options;
using StackExchange.Redis;

namespace SKF.Functions.Services
{
    public class CacheService
    {
        private readonly CacheOptions _opts;
        private readonly ConnectionMultiplexer? _redis;
        private readonly Dictionary<string, (string val, DateTimeOffset expires)> _mem = new();

        public CacheService(IOptions<CacheOptions> options)
        {
            _opts = options.Value;
            if (!string.IsNullOrWhiteSpace(_opts.REDIS_CONNECTION_STRING))
            {
                _redis = ConnectionMultiplexer.Connect(_opts.REDIS_CONNECTION_STRING);
            }
        }

        private static string Key(string product, string attr) =>
            $"skf:qa:{product.Trim().ToLowerInvariant()}:{attr.Trim().ToLowerInvariant()}";

        public async Task<string?> GetAsync(string product, string attr)
        {
            var key = Key(product, attr);

            if (_redis != null)
            {
                var db = _redis.GetDatabase();
                return await db.StringGetAsync(key);
            }

            if (_mem.TryGetValue(key, out var entry))
            {
                if (DateTimeOffset.UtcNow < entry.expires) return entry.val;
                _mem.Remove(key);
            }
            return null;
        }

        public async Task SetAsync(string product, string attr, string value)
        {
            var key = Key(product, attr);
            var ttl = TimeSpan.FromSeconds(Math.Max(60, _opts.DefaultTtlSeconds));

            if (_redis != null)
            {
                var db = _redis.GetDatabase();
                await db.StringSetAsync(key, value, ttl);
                return;
            }

            _mem[key] = (value, DateTimeOffset.UtcNow.Add(ttl));
        }
    }
}