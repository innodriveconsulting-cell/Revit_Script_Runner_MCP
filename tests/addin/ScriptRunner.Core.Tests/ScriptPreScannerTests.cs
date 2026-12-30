using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Tests;

public sealed class ScriptPreScannerTests
{
    [Theory]
    [InlineData("from Autodesk.Revit.UI import TaskDialog\nTaskDialog.Show('a', 'b')\n", 2)]
    [InlineData("import clr\nclr.AddReference('System.Windows.Forms')\n", 2)]
    [InlineData("name = input('name?')\n", 1)]
    [InlineData("ref = uidoc.Selection.PickObject(ObjectType.Element)\n", 1)]
    public void RefusesUserInterface(string code, int line)
    {
        ScanFinding finding = Assert.Single(ScriptPreScanner.Scan(code), f => f.Blocking);
        Assert.Equal(line, finding.Line);
    }

    [Theory]
    [InlineData("doc.Save()\n")]
    [InlineData("doc.SynchronizeWithCentral(opts, sync)\n")]
    [InlineData("fdoc.Close(False)\n")]
    [InlineData("app.DocumentChanged += on_change\n")]
    [InlineData("UpdaterRegistry.RegisterUpdater(u)\n")]
    [InlineData("while True:\n    x = 1\n")]
    [InlineData("try:\n    x = 1\nexcept:\n    pass\n")]
    [InlineData("try:\n    x = 1\nexcept BaseException as e:\n    pass\n")]
    public void WarnsButAllows(string code)
    {
        IReadOnlyList<ScanFinding> findings = ScriptPreScanner.Scan(code);
        Assert.NotEmpty(findings);
        Assert.All(findings, f => Assert.False(f.Blocking));
    }

    [Theory]
    [InlineData("while True:\n    if done():\n        break\n")]
    [InlineData("def f():\n    while True:\n        return 1\n")]
    [InlineData("# TaskDialog.Show('commented out')\nOUT = 1\n")]
    [InlineData("try:\n    x = 1\nexcept Exception:\n    pass\n")]
    [InlineData("x = my_input(3)\n")]
    [InlineData("x = 1\ny += 2\n")]
    public void IgnoresSafePatterns(string code) => Assert.Empty(ScriptPreScanner.Scan(code));

    [Fact]
    public void NotesQuoteTheMatchedLineWithTheRightNumber()
    {
        IReadOnlyList<ScanFinding> findings = ScriptPreScanner.Scan("import clr\r\n\r\n# comment\r\n    doc.Save()  # keep\r\n");
        ScanFinding finding = Assert.Single(findings);
        Assert.Equal(4, finding.Line);
        Assert.Equal("doc.Save()  # keep", finding.Source);
        Assert.StartsWith("Warning: line 4 ('doc.Save()  # keep'): Save on the target document", ScriptPreScanner.Describe(finding), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("fdoc = doc.EditFamily(f)\nfdoc.SaveAs(path, opts)\nfdoc.Close(False)\n", 2)]
    [InlineData("family_doc.Save()\n", 1)]
    public void SavingAnotherDocumentIsOnlyANote(string code, int count)
    {
        IReadOnlyList<ScanFinding> findings = ScriptPreScanner.Scan(code);
        Assert.Equal(count, findings.Count);
        Assert.All(findings, f => Assert.True(f.Informational));
        Assert.StartsWith("Note: line", ScriptPreScanner.Describe(findings[0]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("doc.SaveAs(path)\n")]
    [InlineData("uidoc.Document.Save()\n")]
    [InlineData("DocumentManager.Instance.CurrentDBDocument.Close(False)\n")]
    public void SavingTheTargetDocumentIsAWarning(string code)
    {
        ScanFinding finding = Assert.Single(ScriptPreScanner.Scan(code));
        Assert.False(finding.Informational);
    }

    [Fact]
    public void LimitsAboveConfigAreLoweredWithANote()
    {
        var parameters = new System.Text.Json.Nodes.JsonObject { ["code"] = "x = 1\n", ["mode"] = "dry_run", ["timeout_s"] = 600, ["max_memory_mb"] = 9000 };
        RunRequest request = RunRequestParser.Parse(parameters, "abc", new Policy.RunnerConfig(), out string? rejection)!;
        Assert.Null(rejection);
        Assert.Equal(300, request.TimeoutSeconds);
        Assert.Equal(2048, request.MaxMemoryMegabytes);
        Assert.Contains(request.ScanWarnings, n => n.Contains("timeout_s 600 was lowered", StringComparison.Ordinal));
        Assert.Contains(request.ScanWarnings, n => n.Contains("max_memory_mb 9000 was lowered", StringComparison.Ordinal));
    }

    [Fact]
    public void ParserRejectsBlockingScriptWithLineNumber()
    {
        var parameters = new System.Text.Json.Nodes.JsonObject { ["code"] = "x = 1\nTaskDialog.Show('a','b')\n", ["mode"] = "dry_run" };
        Assert.Null(RunRequestParser.Parse(parameters, "abc", out string? rejection));
        Assert.Contains("line 2", rejection, StringComparison.Ordinal);
    }

    [Fact]
    public void ParserCarriesWarningsIntoTheRequest()
    {
        var parameters = new System.Text.Json.Nodes.JsonObject { ["code"] = "doc.Save()\n", ["mode"] = "dry_run", ["max_memory_mb"] = 256 };
        RunRequest request = RunRequestParser.Parse(parameters, "abc", out _)!;
        Assert.Single(request.ScanWarnings);
        Assert.Equal(256L * 1024 * 1024, request.Limits.MaxManagedMemoryGrowthBytes);
    }

    /// <summary>Existing Dynamo scripts must never be refused by the scan.</summary>
    [Fact]
    public void SampleScriptsAreNotRefused()
    {
        string folder = Environment.GetEnvironmentVariable("SCRIPT_RUNNER_SAMPLE_SCRIPTS") ?? string.Empty;
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            return; // Set SCRIPT_RUNNER_SAMPLE_SCRIPTS to a folder of .py scripts to run this check.
        }

        string[] scripts = Directory.GetFiles(folder, "*.py");
        Assert.NotEmpty(scripts);
        foreach (string script in scripts)
        {
            Assert.DoesNotContain(ScriptPreScanner.Scan(File.ReadAllText(script)), f => f.Blocking);
        }
    }
}

public sealed class LiveCollectorDeleteTests
{
    [Theory]
    [InlineData("for e in FilteredElementCollector(doc).OfClass(Pipe):\n    doc.Delete(e.Id)\n", 2)]
    [InlineData("pipes = FilteredElementCollector(doc).OfClass(Pipe)\nt.Start()\nfor p in pipes:\n    if p.Name == 'x':\n        doc.Delete(p.Id)\n", 5)]
    [InlineData("col = FilteredElementCollector(doc)\nfor p in col.OfCategory(c).WhereElementIsNotElementType():\n    doc.Delete(p.Id)\n", 3)]
    public void WarnsAboutDeletingInsideALiveCollectorLoop(string code, int line)
    {
        ScanFinding finding = Assert.Single(ScriptPreScanner.Scan(code));
        Assert.False(finding.Blocking);
        Assert.Equal(line, finding.Line);
        Assert.Contains("list(", finding.Message, StringComparison.Ordinal);
        Assert.Contains("for ", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("for e in list(FilteredElementCollector(doc).OfClass(Pipe)):\n    doc.Delete(e.Id)\n")]
    [InlineData("pipes = FilteredElementCollector(doc).OfClass(Pipe).ToElements()\nfor p in pipes:\n    doc.Delete(p.Id)\n")]
    [InlineData("ids = FilteredElementCollector(doc).OfClass(Pipe).ToElementIds()\nfor i in ids:\n    doc.Delete(i)\n")]
    [InlineData("pipes = FilteredElementCollector(doc).OfClass(Pipe)\npipes = list(pipes)\nfor p in pipes:\n    doc.Delete(p.Id)\n")]
    [InlineData("for e in FilteredElementCollector(doc).OfClass(Pipe):\n    print(e.Id)\ndoc.Delete(x)\n")]
    public void StaysQuietWhenTheLoopIsOverACopy(string code)
    {
        Assert.Empty(ScriptPreScanner.Scan(code));
    }
}
