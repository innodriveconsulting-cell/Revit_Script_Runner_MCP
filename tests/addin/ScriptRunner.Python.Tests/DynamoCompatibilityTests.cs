using System.Collections;
using ScriptRunner.Core.Scripting;
using ScriptRunner.Python.Tests.Interop;

namespace ScriptRunner.Python.Tests;

public sealed class DynamoCompatibilityTests
{
    private static readonly IronPythonEngine Engine = new([typeof(FamilyLoader).Assembly]);

    private static ScriptOutcome Run(string code, object? services = null) =>
        Engine.Execute(new ScriptRequest(code, "dynamo_script.py", new Dictionary<string, object?>(), [], null, services));

    private const string DynamoHeader = """
        import clr
        clr.AddReference("ScriptRunner.Python.Tests")
        clr.AddReference("RevitServices")
        clr.AddReference("RevitNodes")
        clr.AddReference("ProtoGeometry")
        from RevitServices.Persistence import DocumentManager
        from RevitServices.Transactions import TransactionManager

        """;

    [Fact]
    public void DynamoHeaderAndTransactionManagerWork()
    {
        var services = new FakeDynamoServices();
        ScriptOutcome outcome = Run(
            DynamoHeader + """
            doc = DocumentManager.Instance.CurrentDBDocument
            TransactionManager.Instance.ForceCloseTransaction()
            TransactionManager.Instance.EnsureInTransaction(doc)
            TransactionManager.Instance.TransactionTaskDone()
            OUT = doc is DocumentManager.Instance.CurrentDBDocument
            """,
            services);
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal(true, outcome.Out);
        Assert.Equal(["close", "ensure:True", "done"], services.Calls);
    }

    [Fact]
    public void AddReferenceByNameUsesTheAlreadyLoadedAssembly()
    {
        // Stands in for clr.AddReference("RevitAPI") inside Revit, where RevitAPI is already loaded.
        ScriptOutcome outcome = Run("import clr\nclr.AddReference('ScriptRunner.Python.Tests')\nfrom ScriptRunner.Python.Tests.Interop import FamilySource\nOUT = str(FamilySource.Project)\n");
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal("Project", outcome.Out);
    }

    [Fact]
    public void RealAssemblyReferencesStillWork()
    {
        ScriptOutcome outcome = Run("import clr\nclr.AddReference('System.Xml')\nimport System.Xml\nOUT = 'ok'\n");
        Assert.True(outcome.Succeeded, outcome.Traceback);
    }

    [Fact]
    public void WithoutRevitTheShimExplainsItself()
    {
        ScriptOutcome outcome = Run(DynamoHeader + "doc = DocumentManager.Instance.CurrentDBDocument\n");
        Assert.False(outcome.Succeeded);
        Assert.Contains("only available when Script Runner runs the script inside Revit", outcome.Traceback, StringComparison.Ordinal);
    }

    [Fact]
    public void HostIsUnboundAfterTheRun()
    {
        Assert.True(Run(DynamoHeader + "doc = DocumentManager.Instance.CurrentDBDocument\n", new FakeDynamoServices()).Succeeded);
        Assert.False(Run(DynamoHeader + "doc = DocumentManager.Instance.CurrentDBDocument\n").Succeeded);
    }

    [Fact]
    public void DynamoGeometryLibrariesGiveAnExplainedError()
    {
        ScriptOutcome outcome = Run(DynamoHeader + "import Revit\nclr.ImportExtensions(Revit.Elements)\n");
        Assert.False(outcome.Succeeded);
        Assert.Contains(outcome.Notes, n => n.Contains("not available in Script Runner", StringComparison.Ordinal));
    }

    [Fact]
    public void PythonClassImplementsInterfaceWithOutParameters()
    {
        // The usual IFamilyLoadOptions implementation in Dynamo scripts.
        ScriptOutcome outcome = Run("""
            from ScriptRunner.Python.Tests.Interop import IFamilyLoadOptions, FamilySource, FamilyLoader

            class LoadOpts(IFamilyLoadOptions):
                __namespace__ = "SampleLoadOptions"
                def OnFamilyFound(self, familyInUse, overwriteParameterValues):
                    try:
                        overwriteParameterValues.Value = True
                        return True
                    except Exception:
                        return (True, True)
                def OnSharedFamilyFound(self, sharedFamily, familyInUse, source, overwriteParameterValues):
                    try:
                        source.Value = FamilySource.Family
                        overwriteParameterValues.Value = True
                        return True
                    except Exception:
                        return (True, FamilySource.Family, True)

            OUT = FamilyLoader.Load(LoadOpts())
            """);
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal("True,True,True,Family,True", outcome.Out);
    }

    [Fact]
    public void ElementIdFromPythonIntUsesTheInt64Constructor()
    {
        ScriptOutcome outcome = Run("""
            from ScriptRunner.Python.Tests.Interop import ElementId, BuiltInCategory
            OUT = [ElementId(1430794).Value, ElementId(BuiltInCategory.OST_Walls).Value, ElementId(12345678901).Value]
            """);
        Assert.True(outcome.Succeeded, outcome.Traceback);
        var values = ((IList)outcome.Out!).Cast<object>().Select(v => Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal([1430794L, -2000011L, 12345678901L], values);
    }

    [Fact]
    public void LoadFamilyOverloadResultIsTruthy()
    {
        // Scripts usually only test the result for truth: either overload must give a truthy value.
        ScriptOutcome outcome = Run("""
            from ScriptRunner.Python.Tests.Interop import FakeDocument
            result = FakeDocument().LoadFamily("C:\\temp\\family.rfa")
            OUT = [bool(result), type(result).__name__]
            """);
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal(true, ((IList)outcome.Out!)[0]);
    }

    [Fact]
    public void StrOfEnumIsBareNameLikeCommitStatus()
    {
        ScriptOutcome outcome = Run("from ScriptRunner.Python.Tests.Interop import FamilySource\nOUT = str(FamilySource.Family) == 'Family'\n");
        Assert.Equal(true, outcome.Out);
    }
}
