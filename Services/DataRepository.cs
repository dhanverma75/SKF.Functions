using System.Text.Json;
using SKF.Functions.Models;
using SKF.Functions.Options;
using Microsoft.Extensions.Options;

namespace SKF.Functions.Services
{
    public class DataRepository
    {
        private readonly Dictionary<string, ProductRecord> _index =
            new(StringComparer.OrdinalIgnoreCase);

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public DataRepository(IOptions<DataOptions> options)
        {
            Load(options.Value.DATA_FILE_1);
            Load(options.Value.DATA_FILE_2);
        }

        private void Load(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            // Supports two formats:
            // 1) Flat product JSON with arrays (dimensions/properties/performance...) -> convert
            // 2) Already-normalized list of ProductRecord
            using var fs = File.OpenRead(path);
            using var doc = JsonDocument.Parse(fs);

            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                // Already normalized
                var list = JsonSerializer.Deserialize<List<ProductRecord>>(doc, JsonOpts) ?? new();
                foreach (var p in list)
                {
                    if (!string.IsNullOrWhiteSpace(p.ProductCode))
                        _index[p.ProductCode.Trim()] = p;
                }
                return;
            }

            // Convert SKF flat JSON into ProductRecord
            var root = doc.RootElement;
            var title = root.GetProperty("title").GetString() ?? root.GetProperty("designation").GetString() ?? "";
            var system = root.TryGetProperty("system", out var sysEl) ? sysEl.GetString() : "metric";

            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("dimensions", out var dims) && dims.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in dims.EnumerateArray())
                {
                    var name = d.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                    var val = d.TryGetProperty("value", out var vEl) ? vEl.ToString() : null;
                    var unit = d.TryGetProperty("unit", out var uEl) ? uEl.GetString() : null;

                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(val)) continue;

                    if (name.Contains("Outside diameter", StringComparison.OrdinalIgnoreCase))
                        attrs["outer_diameter"] = val;
                    else if (name.Contains("Bore diameter", StringComparison.OrdinalIgnoreCase))
                        attrs["inner_diameter"] = val;
                    else if (name.Contains("Width", StringComparison.OrdinalIgnoreCase))
                        attrs["width"] = val;

                    if (!string.IsNullOrWhiteSpace(unit))
                        attrs["unit"] = unit!;
                }
            }

            // Fallbacks if unit missing
            if (!attrs.ContainsKey("unit") && string.Equals(system, "metric", StringComparison.OrdinalIgnoreCase))
                attrs["unit"] = "mm";

            var product = new ProductRecord
            {
                ProductCode = title.Trim(),
                Attributes = attrs
            };

            if (!string.IsNullOrWhiteSpace(product.ProductCode))
                _index[product.ProductCode] = product;
        }

        public ProductRecord? GetProduct(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;

            if (_index.TryGetValue(code, out var p)) return p;

            // Try relaxed variants (trim spaces, case-insensitive)
            var alt = code.Replace("  ", " ").Trim();
            if (_index.TryGetValue(alt, out p)) return p;

            // Remove spaces for comparison
            var noSpace = new string(code.Where(c => !char.IsWhiteSpace(c)).ToArray());
            foreach (var key in _index.Keys)
            {
                var kNoSpace = new string(key.Where(c => !char.IsWhiteSpace(c)).ToArray());
                if (string.Equals(noSpace, kNoSpace, StringComparison.OrdinalIgnoreCase))
                    return _index[key];
            }

            return null;
        }
    }
}