namespace ScriptRunner.Python.Tests.Interop;

// Small .NET types with the same signature shapes as the Revit API members the Dynamo scripts use,
// so IronPython's behaviour can be tested without Revit.
#pragma warning disable CA1822 // Instance members on purpose: they mimic Revit API instance members.

public enum FamilySource
{
    Project,
    Family,
}

public enum BuiltInCategory
{
    OST_Walls = -2000011,
}

/// <summary>Same shape as Autodesk.Revit.DB.IFamilyLoadOptions (out parameters).</summary>
public interface IFamilyLoadOptions
{
    bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues);

    bool OnSharedFamilyFound(object? sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues);
}

/// <summary>Calls the options the way Revit's LoadFamily does.</summary>
public static class FamilyLoader
{
    public static string Load(IFamilyLoadOptions options)
    {
        bool found = options.OnFamilyFound(true, out bool overwrite);
        bool shared = options.OnSharedFamilyFound(null, true, out FamilySource source, out bool overwriteShared);
        return found + "," + overwrite + "," + shared + "," + source + "," + overwriteShared;
    }
}

/// <summary>Same overload shapes as Autodesk.Revit.DB.ElementId in Revit 2024+.</summary>
public sealed class ElementId
{
    public ElementId(long value) => Value = value;

    public ElementId(BuiltInCategory category) => Value = (long)category;

    public long Value { get; }
}

/// <summary>Same overload shapes as Document.LoadFamily(string) / LoadFamily(string, out Family).</summary>
public sealed class FakeDocument
{
    public bool LoadFamily(string path) => path.Length > 0;

    public bool LoadFamily(string path, out object? family)
    {
        family = path;
        return path.Length > 0;
    }
}

/// <summary>Records the RevitServices calls a script makes.</summary>
public sealed class FakeDynamoServices
{
    public object CurrentDBDocument { get; } = new FakeDocument();

    public object? CurrentUIDocument => null;

    public object? CurrentUIApplication => null;

    public List<string> Calls { get; } = [];

    public void EnsureInTransaction(object document) => Calls.Add("ensure:" + (document == CurrentDBDocument));

    public void TransactionTaskDone() => Calls.Add("done");

    public void ForceCloseTransaction() => Calls.Add("close");
}
