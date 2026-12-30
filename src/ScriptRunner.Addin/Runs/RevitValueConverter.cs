using System.Text.Json.Nodes;
using Autodesk.Revit.DB;

namespace ScriptRunner.Addin.Runs;

/// <summary>Converts Revit objects in OUT: Element to {id, category, name}, ElementId to int, XYZ to [x, y, z].</summary>
internal static class RevitValueConverter
{
    public static JsonNode? Convert(object value) => value switch
    {
        ElementId id => JsonValue.Create(id.Value),
        Element element => ConvertElement(element),
        XYZ point => new JsonArray(point.X, point.Y, point.Z),
        _ => null,
    };

    private static JsonObject ConvertElement(Element element)
    {
        if (!element.IsValidObject)
        {
            return new JsonObject { ["id"] = null, ["category"] = null, ["name"] = "<deleted or invalid element>" };
        }

        string? name;
        try
        {
            name = element.Name;
        }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException)
        {
            name = null;
        }

        return new JsonObject
        {
            ["id"] = element.Id.Value,
            ["category"] = element.Category?.Name,
            ["name"] = name,
        };
    }
}
