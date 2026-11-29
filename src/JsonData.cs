using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApexCamera;

public static class JsonData
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
