using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using SKF.Functions.Services;

namespace SKF.Functions;

public class AskFunction
{
    private readonly OpenAIExtractionService _extract;
    private readonly DataRepository _data;
    private readonly CacheService _cache;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public AskFunction(OpenAIExtractionService extract, DataRepository data, CacheService cache)
    {
        _extract = extract;
        _data = data;
        _cache = cache;
    }

    [Function("ask")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "ask")] HttpRequestData req)
    {
        try
        {
            using var reader = new StreamReader(req.Body);
            var body = await reader.ReadToEndAsync();
            var payload = JsonSerializer.Deserialize<Dictionary<string, string>>(body, JsonOpts) ?? new();
            if (!payload.TryGetValue("query", out var query) || string.IsNullOrWhiteSpace(query))
                return await BadRequest(req, "Missing 'query'.");

            var extraction = await _extract.ExtractAsync(query);
            if (string.IsNullOrWhiteSpace(extraction.ProductCode) ||
                string.IsNullOrWhiteSpace(extraction.NormalizedAttribute))
            {
                return await Ok(req, "I'm sorry, I couldn't identify the product and attribute from your question.");
            }

            var productCode = extraction.ProductCode!;
            var attribute = extraction.NormalizedAttribute!;

            var cached = await _cache.GetAsync(productCode, attribute);
            if (!string.IsNullOrEmpty(cached))
                return await Ok(req, cached);

            var product = _data.GetProduct(productCode);
            if (product is null)
                return await Ok(req, $"I'm sorry, I can't find product '{productCode}' in the datasheets.");

            // Flexible attribute lookup
            if (!TryGetAttribute(product.Attributes, attribute, out var value))
                return await Ok(req, $"I'm sorry, I can't find the {attribute.Replace('_', ' ')} for {productCode}.");

            var unit = TryGetAttribute(product.Attributes, "unit", out var u) ? u : null;
            var friendlyAttr = attribute.Replace('_', ' ');
            var answer = string.IsNullOrWhiteSpace(unit)
                ? $"The {friendlyAttr} of the {productCode} bearing is {value}."
                : $"The {friendlyAttr} of the {productCode} bearing is {value} {unit}.";

            await _cache.SetAsync(productCode, attribute, answer);
            return await Ok(req, answer);
        }
        catch
        {
            return await ServerError(req, "Unexpected error.");
        }
    }

    private static bool TryGetAttribute(Dictionary<string, string> attrs, string key, out string value)
    {
        value = "";
        if (attrs.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v))
        {
            value = v; return true;
        }

        // Common alternates
        var alternates = key switch
        {
            "width" => new[] { "W", "Width", "B" },
            "height" => new[] { "H", "Height" },
            "diameter" => new[] { "Diameter", "Dia" },
            "outer_diameter" => new[] { "OD", "OuterDiameter", "Outer Diameter", "Outside diameter", "D" },
            "inner_diameter" => new[] { "ID", "InnerDiameter", "Inner Diameter", "Bore", "Bore diameter", "d" },
            "unit" => new[] { "Unit" },
            _ => Array.Empty<string>()
        };

        foreach (var k in alternates)
        {
            if (attrs.TryGetValue(k, out var vv) && !string.IsNullOrWhiteSpace(vv))
            {
                value = vv; return true;
            }
        }
        return false;
    }

    private static async Task<HttpResponseData> Ok(HttpRequestData req, string message)
    {
        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteStringAsync(JsonSerializer.Serialize(new { answer = message }, JsonOpts));
        return res;
    }

    private static async Task<HttpResponseData> BadRequest(HttpRequestData req, string message)
    {
        var res = req.CreateResponse(HttpStatusCode.BadRequest);
        await res.WriteStringAsync(JsonSerializer.Serialize(new { error = message }, JsonOpts));
        return res;
    }

    private static async Task<HttpResponseData> ServerError(HttpRequestData req, string message)
    {
        var res = req.CreateResponse(HttpStatusCode.InternalServerError);
        await res.WriteStringAsync(JsonSerializer.Serialize(new { error = message }, JsonOpts));
        return res;
    }
}
