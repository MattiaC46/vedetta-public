using System.Text;
using System.Text.Json;

namespace Vedetta.Agent.Core.Json;

/// <summary>Opzioni JSON comuni dell'agent: camelCase come il server.</summary>
public static class AgentJson
{
    public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static byte[] SerializeToUtf8(object value) =>
        JsonSerializer.SerializeToUtf8Bytes(value, value.GetType(), Options);

    public static T? Deserialize<T>(byte[] utf8Json) where T : class =>
        JsonSerializer.Deserialize<T>(utf8Json, Options);

    public static T? Deserialize<T>(string json) where T : class =>
        JsonSerializer.Deserialize<T>(json, Options);

    public static string ToText(byte[] utf8Json) => Encoding.UTF8.GetString(utf8Json);
}
