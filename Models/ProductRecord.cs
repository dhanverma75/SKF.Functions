using System.Text.Json.Serialization;

namespace SKF.Functions.Models
{
    public class ProductRecord
    {
        [JsonPropertyName("product_code")]
        public string ProductCode { get; set; } = string.Empty;

        [JsonPropertyName("attributes")]
        public Dictionary<string, string> Attributes { get; set; } = new();
    }
}