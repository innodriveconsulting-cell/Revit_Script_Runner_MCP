using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;

namespace ScriptRunner.Core.Runs;

/// <summary>
/// Converts the script's <c>OUT</c> value to JSON: primitives, lists and dicts as-is; host types
/// through a converter (for example Revit <c>Element</c>); anything else as its string form.
/// Limits size, depth and item count so a huge or endless value cannot stall the run.
/// </summary>
public sealed class OutSerializer
{
    /// <summary>Largest serialised OUT, in bytes of UTF-8 JSON.</summary>
    public const int MaxBytes = 200 * 1024;

    /// <summary>Most items read from one list, dict or iterable.</summary>
    public const int MaxItems = 10_000;

    /// <summary>Deepest nesting followed.</summary>
    public const int MaxDepth = 64;

    private readonly Func<object, JsonNode?>? _hostConverter;

    /// <summary>Initializes a new instance of the <see cref="OutSerializer"/> class.</summary>
    /// <param name="hostConverter">Converts host types; returns <see langword="null"/> for types it does not handle.</param>
    public OutSerializer(Func<object, JsonNode?>? hostConverter = null)
    {
        _hostConverter = hostConverter;
    }

    /// <summary>Serialises a value.</summary>
    /// <param name="value">The OUT value.</param>
    /// <param name="notes">Receives notes about truncation.</param>
    /// <returns>The JSON value.</returns>
    public JsonNode? Serialize(object? value, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var state = new State();
        JsonNode? node = Convert(value, 0, state);
        if (state.ItemsCut)
        {
            notes.Add("OUT truncated: a list, dict or iterable had more than " + MaxItems.ToString(CultureInfo.InvariantCulture) + " items; the rest were dropped.");
        }

        if (state.DepthCut)
        {
            notes.Add("OUT truncated: nesting deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " levels was replaced by \"<too deep>\".");
        }

        if (state.CycleCut)
        {
            notes.Add("OUT contained a reference cycle; repeated objects were replaced by \"<cycle>\".");
        }

        string json = node?.ToJsonString() ?? "null";
        int bytes = Encoding.UTF8.GetByteCount(json);
        if (bytes <= MaxBytes)
        {
            return node;
        }

        notes.Add("OUT truncated: its JSON was " + (bytes / 1024).ToString(CultureInfo.InvariantCulture)
            + " KB; 'out' holds the first 200 KB of that JSON as a string. Return a summary instead of raw data.");
        return JsonValue.Create(TruncateUtf8(json, MaxBytes));
    }

    private static string TruncateUtf8(string text, int maxBytes)
    {
        int length = Math.Min(text.Length, maxBytes);
        while (length > 0 && Encoding.UTF8.GetByteCount(text.AsSpan(0, length)) > maxBytes)
        {
            length -= Math.Max(1, length / 100);
        }

        return text[..length];
    }

    private JsonNode? Convert(object? value, int depth, State state)
    {
        switch (value)
        {
            case null:
                return null;
            case string s:
                return JsonValue.Create(s);
            case bool b:
                return JsonValue.Create(b);
            case int or long or short or byte or sbyte or uint or ushort or ulong or decimal:
                return JsonValue.Create(System.Convert.ToDecimal(value, CultureInfo.InvariantCulture));
            case BigInteger big:
                return big >= long.MinValue && big <= long.MaxValue
                    ? JsonValue.Create((long)big)
                    : JsonValue.Create(big.ToString(CultureInfo.InvariantCulture));
            case double d:
                return double.IsFinite(d) ? JsonValue.Create(d) : JsonValue.Create(d.ToString(CultureInfo.InvariantCulture));
            case float f:
                return float.IsFinite(f) ? JsonValue.Create(f) : JsonValue.Create(f.ToString(CultureInfo.InvariantCulture));
            case char c:
                return JsonValue.Create(c.ToString());
            case Enum e:
                return JsonValue.Create(e.ToString());
            default:
                break;
        }

        if (_hostConverter?.Invoke(value) is JsonNode hosted)
        {
            return hosted;
        }

        if (depth >= MaxDepth)
        {
            state.DepthCut = true;
            return JsonValue.Create("<too deep>");
        }

        if (value is IDictionary or IEnumerable)
        {
            if (!state.Visiting.Add(value))
            {
                state.CycleCut = true;
                return JsonValue.Create("<cycle>");
            }

            try
            {
                return value is IDictionary dictionary ? ConvertDictionary(dictionary, depth, state) : ConvertSequence((IEnumerable)value, depth, state);
            }
            finally
            {
                state.Visiting.Remove(value);
            }
        }

        return JsonValue.Create(value.ToString() ?? string.Empty);
    }

    private JsonObject ConvertDictionary(IDictionary dictionary, int depth, State state)
    {
        var result = new JsonObject();
        int count = 0;
        foreach (DictionaryEntry entry in dictionary)
        {
            if (++count > MaxItems)
            {
                state.ItemsCut = true;
                break;
            }

            string key = entry.Key as string ?? System.Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? "None";
            result[key] = Convert(entry.Value, depth + 1, state);
        }

        return result;
    }

    private JsonArray ConvertSequence(IEnumerable sequence, int depth, State state)
    {
        var result = new JsonArray();
        int count = 0;
        foreach (object? item in sequence)
        {
            if (++count > MaxItems)
            {
                state.ItemsCut = true;
                break;
            }

            result.Add(Convert(item, depth + 1, state));
        }

        return result;
    }

    private sealed class State
    {
        public HashSet<object> Visiting { get; } = new(ReferenceEqualityComparer.Instance);

        public bool ItemsCut { get; set; }

        public bool DepthCut { get; set; }

        public bool CycleCut { get; set; }
    }
}
