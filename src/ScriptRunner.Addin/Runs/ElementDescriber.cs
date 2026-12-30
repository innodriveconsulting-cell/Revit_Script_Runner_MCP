using Autodesk.Revit.DB;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Addin.Runs;

/// <summary>
/// Reads name, category, class, type and family of changed elements for the result.
/// THREADING RULE: Revit's main thread only.
/// </summary>
internal static class ElementDescriber
{
    /// <summary>Returns the element's category name; a family reports its family category.</summary>
    public static string? CategoryName(Element? element) =>
        element?.Category?.Name ?? (element as Family)?.FamilyCategory?.Name;

    /// <summary>
    /// Classifies an element for the summary: plain <c>Element</c> objects in a subcategory (the
    /// center-line parts of pipes and fittings) or with no category, and graphics styles, are
    /// Revit-internal; element types and families are types; the rest are placed instances.
    /// </summary>
    public static ElementRole Role(Element? element) => element switch
    {
        null => ElementRole.Unknown,
        GraphicsStyle => ElementRole.Ignored,
        ElementType or Family => ElementRole.Type,
        _ when element.GetType() == typeof(Element) && (element.Category is null || element.Category.Parent is not null) => ElementRole.Ignored,
        _ => ElementRole.Instance,
    };

    /// <summary>Describes an element, or returns <see langword="null"/> when it does not exist (now).</summary>
    public static ElementDetail? Describe(Document document, long id)
    {
        Element? element = document.GetElement(new ElementId(id));
        if (element is null || !element.IsValidObject)
        {
            return null;
        }

        string? typeName = null;
        string? familyName = null;
        bool isType = element is ElementType or Family;
        if (element is ElementType elementType)
        {
            familyName = Safe(() => elementType.FamilyName);
        }
        else if (element is Family family)
        {
            familyName = Safe(() => family.Name);
        }
        else
        {
            ElementId typeId = element.GetTypeId();
            if (typeId != ElementId.InvalidElementId && document.GetElement(typeId) is ElementType type)
            {
                typeName = Safe(() => type.Name);
                familyName = Safe(() => type.FamilyName);
            }
        }

        return new ElementDetail(
            id,
            Name: Empty(Safe(() => element.Name)),
            Category: CategoryName(element),
            ClassName: element.GetType().Name,
            TypeName: Empty(typeName),
            FamilyName: Empty(familyName),
            IsType: isType);
    }

    private static string? Empty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string? Safe(Func<string?> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
        {
            return null;
        }
    }
}
