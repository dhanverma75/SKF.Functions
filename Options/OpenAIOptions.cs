namespace SKF.Functions.Options
{
    public class OpenAIOptions
    {
        public string? OPENAI_ENDPOINT { get; set; }
        public string? OPENAI_API_KEY { get; set; }
        public string OPENAI_DEPLOYMENT { get; set; } = "gpt-4o-mini";
        public string OPENAI_API_VERSION { get; set; } = "2024-08-01-preview";
    }
}
