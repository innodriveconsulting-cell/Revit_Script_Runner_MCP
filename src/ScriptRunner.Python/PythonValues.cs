using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using IronPython.Runtime;

namespace ScriptRunner.Python;

/// <summary>Converts JSON inputs to native Python values (list, dict, int, float, str, bool, None).</summary>
internal static class PythonValues
{
    public static PythonList ToList(JsonArray array)
    {
        var list = new PythonList();
        foreach (JsonNode? item in array)
        {
            list.append(ToPython(item));
        }

        return list;
    }

    public static object? ToPython(JsonNode? node)
    {
        switch (node)
        {
            case null:
                return null;
            case JsonArray array:
                return ToList(array);
            case JsonObject obj:
                var dict = new PythonDictionary();
                foreach (KeyValuePair<string, JsonNode?> pair in obj)
                {
                    dict[pair.Key] = ToPython(pair.Value);
                }

                return dict;
            default:
                break;
        }

        JsonValue value = node.AsValue();
        return value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => Number(value),
            _ => null,
        };
    }

    private static object Number(JsonValue value)
    {
        string text = value.ToJsonString();
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int small))
        {
            return small;
        }

        if (BigInteger.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out BigInteger big))
        {
            return big;
        }

        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
