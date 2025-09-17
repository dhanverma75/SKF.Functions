namespace SKF.Functions.Options
{
    public class CacheOptions
    {
        public string? REDIS_CONNECTION_STRING { get; set; }
        public int DefaultTtlSeconds { get; set; } = 3600;
    }
}