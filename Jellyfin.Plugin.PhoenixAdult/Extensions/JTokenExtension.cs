using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

internal static class JTokenExtension
{
    public static string GetString(this JToken source, string path)
    {
        var token = source?.SelectToken(path);
        if (token == null || token.Type == JTokenType.Null)
        {
            return null;
        }

        var value = token.ToString().Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }

    public static IEnumerable<JToken> GetArray(this JToken source, string path)
        => source?.SelectToken(path) is JArray array ? array.Children() : Enumerable.Empty<JToken>();
}
