using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SKF.Functions.Models;
using SKF.Functions.Options;

namespace SKF.Functions.Services
{
    public class OpenAIExtractionService
    {
        private readonly HttpClient _http;
        private readonly OpenAIOptions _opts;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly Dictionary<string, string> AttrMap =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["width"] = "width",
                ["w"] = "width",
                ["thickness"] = "width",
                ["height"] = "height",
                ["h"] = "height",
                ["diameter"] = "diameter",
                ["d"] = "diameter",
                ["outer diameter"] = "outer_diameter",
                ["od"] = "outer_diameter",
                ["outside diameter"] = "outer_diameter",
                ["inner diameter"] = "inner_diameter",
                ["id"] = "inner_diameter",
                ["bore"] = "inner_diameter",
                ["bore diameter"] = "inner_diameter"
            };

        public OpenAIExtractionService(HttpClient http, IOptions<OpenAIOptions> options)
        {
            _http = http;
            _opts = options.Value;
        }

        public async Task<ExtractionResult> ExtractAsync(string query)
        {
            // Quick heuristics
            var codeGuess = GuessProductCode(query);
            var attrGuess = GuessAttribute(query);

            // Model prompt (extraction-only)
            var system = "You are an information extractor. Output ONLY compact JSON {\"product_code\":string,\"attribute\":string}. " +
                         "Normalize attribute to one of: width, height, diameter, inner_diameter, outer_diameter. No prose.";

            var user =
$@"Question: ""{query}""
Return: {{""product_code"": string, ""attribute"": string}}";

            var reqObj = new
            {
                messages = new[]
                {
                    new { role = "system", content = system },
                    new { role = "user", content = user }
                },
                temperature = 0.0,
                top_p = 0.0,
                max_tokens = 60,
                model = _opts.OPENAI_DEPLOYMENT
            };

            string? product = null;
            string? attribute = null;

            try
            {
                using var req = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{_opts.OPENAI_ENDPOINT}openai/deployments/{_opts.OPENAI_DEPLOYMENT}/chat/completions?api-version={_opts.OPENAI_API_VERSION}");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opts.OPENAI_API_KEY);
                req.Content = new StringContent(JsonSerializer.Serialize(reqObj), Encoding.UTF8, "application/json");

                var resp = await _http.SendAsync(req);
                resp.EnsureSuccessStatusCode();
                var content = await resp.Content.ReadAsStringAsync();

                using var doc = JsonDocument.Parse(content);
                var msg = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();

                if (!string.IsNullOrWhiteSpace(msg))
                {
                    var json = ExtractFirstJsonObject(msg);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var parsed = JsonSerializer.Deserialize<ExtractionResult>(json, JsonOpts);
                        product = parsed?.ProductCode ?? product;
                        attribute = parsed?.Attribute ?? attribute;
                    }
                }
            }
            catch
            {
                // Fail silently to heuristics
            }

            product ??= codeGuess;
            attribute ??= attrGuess;

            var normalizedAttr = NormalizeAttribute(attribute);
            return new ExtractionResult
            {
                ProductCode = product?.Trim(),
                Attribute = attribute,
                NormalizedAttribute = normalizedAttr,
                ConfidenceNote = (codeGuess != null || attrGuess != null) ? "heuristic-fallback" : null
            };
        }

        private static string? GuessProductCode(string query)
        {
            // Capture numeric base + optional letter suffix (e.g., "6205 N")
            var rx = new Regex(@"\b([0-9]{3,5}(?:\s?[A-Za-z]+)?)\b", RegexOptions.IgnoreCase);
            var m = rx.Match(query);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static string? GuessAttribute(string query)
        {
            foreach (var k in AttrMap.Keys)
                if (query.Contains(k, StringComparison.OrdinalIgnoreCase))
                    return k;
            return null;
        }

        private static string? NormalizeAttribute(string? attr)
        {
            if (string.IsNullOrWhiteSpace(attr)) return null;
            if (AttrMap.TryGetValue(attr, out var norm)) return norm;

            foreach (var kv in AttrMap)
                if (attr.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;

            return null;
        }

        private static string? ExtractFirstJsonObject(string text)
        {
            // Robustly extract first {...} block
            int depth = 0, start = -1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '{')
                {
                    if (depth == 0) start = i;
                    depth++;
                }
                else if (text[i] == '}')
                {
                    depth--;
                    if (depth == 0 && start >= 0)
                        return text.Substring(start, i - start + 1);
                }
            }
            return null;
        }
    }
}