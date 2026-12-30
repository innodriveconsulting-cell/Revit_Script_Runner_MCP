using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Protocol;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Tests;

public sealed class RunRequestParserTests
{
    private static JsonObject P(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void ParsesInlineCodeWithDefaults()
    {
        RunRequest? request = RunRequestParser.Parse(P("{\"code\":\"OUT=1\",\"mode\":\"dry_run\"}"), "abc", out string? rejection);
        Assert.Null(rejection);
        Assert.Equal(RunMode.DryRun, request!.Mode);
        Assert.Equal(RunRequestParser.DefaultTimeoutSeconds, request.TimeoutSeconds);
        Assert.Empty(request.Inputs);
        Assert.Null(request.DocumentTitle);
    }

    [Fact]
    public void ParsesAllFields()
    {
        RunRequest? request = RunRequestParser.Parse(
            P("{\"code\":\"x\",\"mode\":\"commit\",\"timeout_s\":30,\"inputs\":[1,\"a\"],\"document\":\"Model\",\"script_name\":\"make.py\"}"),
            "abc",
            out _);
        Assert.Equal(RunMode.Commit, request!.Mode);
        Assert.Equal("commit", request.ModeName);
        Assert.Equal(30, request.TimeoutSeconds);
        Assert.Equal(2, request.Inputs.Count);
        Assert.Equal("Model", request.DocumentTitle);
        Assert.Equal("make.py", request.ScriptName);
    }

    [Theory]
    [InlineData("{\"mode\":\"dry_run\"}")]
    [InlineData("{\"code\":\"x\",\"path\":\"a.py\",\"mode\":\"dry_run\"}")]
    [InlineData("{\"code\":\"x\"}")]
    [InlineData("{\"code\":\"x\",\"mode\":\"keep\"}")]
    [InlineData("{\"code\":\"x\",\"mode\":\"dry_run\",\"timeout_s\":0}")]
    [InlineData("{\"code\":\"x\",\"mode\":\"dry_run\",\"timeout_s\":999999}")]
    [InlineData("{\"code\":\"x\",\"mode\":\"dry_run\",\"inputs\":{\"a\":1}}")]
    [InlineData("{\"code\":5,\"mode\":\"dry_run\"}")]
    public void RejectsMalformedParameters(string json)
    {
        RpcException error = Assert.Throws<RpcException>(() => RunRequestParser.Parse(P(json), "abc", out _));
        Assert.Equal(JsonRpcErrorCodes.InvalidParams, error.Code);
    }

    [Fact]
    public void PathIsRejectedWhileNoFoldersAreAllowed()
    {
        RunRequest? request = RunRequestParser.Parse(P("{\"path\":\"C:\\\\x.py\",\"mode\":\"dry_run\"}"), "abc", out string? rejection);
        Assert.Null(request);
        Assert.Contains("allowedScriptFolders", rejection, StringComparison.Ordinal);
    }
}

public sealed class OutSerializerTests
{
    private static JsonNode? S(object? value, List<string>? notes = null) => new OutSerializer().Serialize(value, notes ?? []);

    [Fact]
    public void PrimitivesListsAndDicts()
    {
        var value = new List<object?> { "a", 1, 2.5, true, null, new Dictionary<string, object?> { ["k"] = new List<object?> { 1L } } };
        Assert.Equal("[\"a\",1,2.5,true,null,{\"k\":[1]}]", S(value)!.ToJsonString());
    }

    [Fact]
    public void HostConverterHandlesKnownTypes()
    {
        var serializer = new OutSerializer(v => v is Uri u ? JsonValue.Create(u.Host) : null);
        Assert.Equal("[\"x.test\",\"other\"]", serializer.Serialize(new object[] { new Uri("http://x.test/"), "other" }, [])!.ToJsonString());
    }

    [Fact]
    public void UnknownObjectsUseToString() => Assert.Equal("02:00:00", S(TimeSpan.FromHours(2))!.GetValue<string>());

    [Fact]
    public void NonFiniteNumbersBecomeStrings() => Assert.Equal("[\"NaN\",\"Infinity\"]", S(new[] { double.NaN, double.PositiveInfinity })!.ToJsonString());

    [Fact]
    public void LongIterablesAreCutWithNote()
    {
        var notes = new List<string>();
        JsonNode? node = S(Enumerable.Range(0, 50_000), notes);
        Assert.Equal(OutSerializer.MaxItems, node!.AsArray().Count);
        Assert.Contains(notes, n => n.Contains("more than", StringComparison.Ordinal));
    }

    [Fact]
    public void EndlessIterableTerminates()
    {
        static IEnumerable<int> Forever()
        {
            int i = 0;
            while (true)
            {
                yield return i++;
            }
        }

        Assert.Equal(OutSerializer.MaxItems, S(Forever())!.AsArray().Count);
    }

    [Fact]
    public void CyclesAreCut()
    {
        var list = new List<object?>();
        list.Add(list);
        var notes = new List<string>();
        Assert.Equal("<cycle>", S(list, notes)!.AsArray()[0]!.GetValue<string>());
        Assert.Contains(notes, n => n.Contains("cycle", StringComparison.Ordinal));
    }

    [Fact]
    public void LargeOutIsTruncatedTo200KbWithNote()
    {
        var notes = new List<string>();
        JsonNode? node = S(Enumerable.Repeat(new string('x', 1000), 1000).ToList(), notes);
        Assert.True(node!.GetValueKind() == JsonValueKind.String);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(node.GetValue<string>()) <= OutSerializer.MaxBytes);
        Assert.Contains(notes, n => n.Contains("200 KB", StringComparison.Ordinal));
    }
}

public sealed class ChangeCollectorTests
{
    [Fact]
    public void ListsAreCappedWithTotalsAHintAndEveryIdForTheLog()
    {
        var c = new ChangeCollector();
        for (long id = 1; id <= 540; id++)
        {
            c.Record("doc", ChangeKind.Modified, id, "Pipes");
        }

        c.Record("doc", ChangeKind.Added, 1000, "Pipes");
        c.SetDetail("doc", new ElementDetail(1000, "PVC 4\"", "Pipes", "Pipe", "PVC SCH 40", "Pipe Types"));
        var result = new RunResult();
        c.WriteTo("doc", result, 50);

        Assert.Equal(540, result.Changes.Counts.Modified);
        Assert.Equal(50, result.Changes.Modified.Count);
        Assert.True(result.Changes.Truncated);
        Assert.Contains(result.Notes, n => n.Contains("modified shows 50 of 540", StringComparison.Ordinal) && n.Contains("full=true", StringComparison.Ordinal));
        Assert.Equal(540, result.Changes.Full!.Modified.Count);
        Assert.Equal("PVC SCH 40", Assert.Single(result.Changes.Added).TypeName);
        Assert.Equal(540, result.ChangeSummaryByCategory.Instances["Pipes"].Modified);
        Assert.Equal([1L, 2L], c.ListedIds("doc", ChangeKind.Modified, 2));
    }

    [Fact]
    public void ADetailCategoryFeedsTheSummary()
    {
        var c = new ChangeCollector();
        c.Record("doc", ChangeKind.Added, 7, null);
        c.SetDetail("doc", new ElementDetail(7, "Valve", "Pipe Accessories", "Family", IsType: true));
        var result = new RunResult();
        c.WriteTo("doc", result);
        Assert.Equal(1, result.ChangeSummaryByCategory.Types["Pipe Accessories"].Added);
        Assert.True(result.Changes.Added[0].IsType);
    }

    [Fact]
    public void ReportsNetChangesPerCategory()
    {
        var c = new ChangeCollector();
        c.Record("doc", ChangeKind.Added, 1, "Pipes");
        c.Record("doc", ChangeKind.Modified, 1, "Pipes");      // new element modified later: still just added
        c.Record("doc", ChangeKind.Added, 2, "Pipes");
        c.Record("doc", ChangeKind.Deleted, 2, null);          // added then deleted: not reported
        c.Record("doc", ChangeKind.Modified, 10, "Walls");
        c.Record("doc", ChangeKind.Modified, 11, "Walls");
        c.Record("doc", ChangeKind.Deleted, 11, null);         // modified then deleted: deleted only
        c.Record("other", ChangeKind.Added, 99, "Pipes");

        var result = new RunResult();
        c.WriteTo("doc", result);
        Assert.Equal([1L], result.Changes.Added.Select(d => d.Id));
        Assert.Equal([10L], result.Changes.Modified.Select(d => d.Id));
        Assert.Equal([11L], result.Changes.Deleted.Select(d => d.Id));
        Assert.Equal("Pipes", result.Changes.Added[0].Category);
        Assert.Equal(1, result.Changes.Counts.Added);
        Assert.False(result.Changes.Truncated);
        Assert.Equal(1, result.ChangeSummaryByCategory.Instances["Pipes"].Added);
        Assert.Equal(1, result.ChangeSummaryByCategory.Instances["Walls"].Modified);
        Assert.Equal(1, result.ChangeSummaryByCategory.Instances["Walls"].Deleted);
        Assert.Equal(["doc", "other"], c.ChangedDocuments.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void DeletedCategoryCanBeResolvedLater()
    {
        var c = new ChangeCollector();
        c.Record("doc", ChangeKind.Deleted, 5, null);
        Assert.Equal([5L], c.DeletedWithoutCategory("doc"));
        c.SetCategory("doc", 5, "Doors");
        var result = new RunResult();
        c.WriteTo("doc", result);
        Assert.Equal(1, result.ChangeSummaryByCategory.Instances["Doors"].Deleted);
    }

    [Fact]
    public void UnknownCategoryHasItsOwnBucket()
    {
        var c = new ChangeCollector();
        c.Record("doc", ChangeKind.Deleted, 5, null);
        var result = new RunResult();
        c.WriteTo("doc", result);
        Assert.Equal(1, result.ChangeSummaryByCategory.Instances[ChangeCollector.DeletedUnknownCategory].Deleted);
    }
}

public sealed class RunLogWriterTests
{
    [Fact]
    public void WritesScriptRequestAndResultWithoutToken()
    {
        using var temp = new TempFolder();
        var writer = new RunLogWriter(new RunnerPaths(temp.Path));
        var parameters = (JsonObject)JsonNode.Parse("{\"code\":\"OUT=1\",\"mode\":\"dry_run\",\"auth\":\"secret\"}")!;
        var result = new RunResult { RunId = "r1", Status = RunStatus.Success };

        string folder = writer.Write(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero), "r1", "OUT=1", parameters, result);

        Assert.EndsWith("20261207-100000-r1", folder, StringComparison.Ordinal);
        Assert.Equal("OUT=1", File.ReadAllText(Path.Combine(folder, "script.py")));
        string request = File.ReadAllText(Path.Combine(folder, "request.json"));
        Assert.DoesNotContain("secret", request, StringComparison.Ordinal);
        Assert.DoesNotContain("OUT=1", request, StringComparison.Ordinal);
        using JsonDocument stored = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "result.json")));
        Assert.Equal("success", stored.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public void RunIdsAreShortAndUnique()
    {
        string a = RunLogWriter.NewRunId();
        Assert.Equal(12, a.Length);
        Assert.NotEqual(a, RunLogWriter.NewRunId());
    }
}

public sealed class ChangeRolesTests
{
    [Fact]
    public void TypesAndInstancesAreCountedApartAndInternalPartsAreLeftOut()
    {
        var c = new ChangeCollector();
        c.Record("doc", ChangeKind.Added, 1, "Pipes", ElementRole.Instance);
        c.Record("doc", ChangeKind.Added, 2, "Pipes", ElementRole.Type);         // a PipeType
        c.Record("doc", ChangeKind.Added, 3, "Center Line", ElementRole.Ignored);
        c.Record("doc", ChangeKind.Modified, 4, null, ElementRole.Ignored);
        var result = new RunResult();
        c.WriteTo("doc", result);

        Assert.Equal(1, result.ChangeSummaryByCategory.Instances["Pipes"].Added);
        Assert.Equal(1, result.ChangeSummaryByCategory.Types["Pipes"].Added);
        Assert.False(result.ChangeSummaryByCategory.Instances.ContainsKey("Center Line"));
        Assert.Equal(2, result.ChangeSummaryByCategory.Ignored);
        Assert.Equal([1L, 2L], result.Changes.Added.Select(d => d.Id));
        Assert.Equal(2, result.Changes.Counts.Added);
        Assert.Equal(0, result.Changes.Counts.Modified);
        Assert.True(result.Changes.Added[1].IsType);
        Assert.Equal(4, result.Changes.Full!.Added.Count + result.Changes.Full.Modified.Count);
        Assert.Equal([1L, 2L], c.ListedIds("doc", ChangeKind.Added, 10));
    }

    [Fact]
    public void ACommitTakesDeletedCategoriesFromItsDryRun()
    {
        var dry = new ChangeCollector();
        dry.Record("doc", ChangeKind.Deleted, 9, null);
        dry.SetCategory("doc", 9, "Piping Systems");          // learnt after the dry run's rollback
        dry.SetRole("doc", 9, ElementRole.Instance);
        var dryResult = new RunResult();
        dry.WriteTo("doc", dryResult);

        var commit = new ChangeCollector();
        commit.Record("doc", ChangeKind.Deleted, 9, null);
        commit.Record("doc", ChangeKind.Deleted, 10, null);
        commit.ApplyKnown("doc", dryResult.Changes.KnownDeleted!);
        var result = new RunResult();
        commit.WriteTo("doc", result);

        Assert.Equal(1, result.ChangeSummaryByCategory.Instances["Piping Systems"].Deleted);
        Assert.Equal(1, result.ChangeSummaryByCategory.Instances[ChangeCollector.DeletedUnknownCategory].Deleted);
    }
}

public sealed class RunLogFullChangesTests
{
    [Fact]
    public void WritesEveryChangedIdNextToTheCappedResult()
    {
        using var temp = new TempFolder();
        var c = new ChangeCollector();
        for (long id = 1; id <= 60; id++)
        {
            c.Record("doc", ChangeKind.Added, id, "Walls");
        }

        var result = new RunResult { RunId = "abcdefabcdef" };
        c.WriteTo("doc", result, 5);
        string folder = new RunLogWriter(new RunnerPaths(temp.Path)).Write(DateTimeOffset.UtcNow, result.RunId, "x", [], result);

        string full = File.ReadAllText(Path.Combine(folder, "changes_full.json"));
        Assert.Contains("60", full, StringComparison.Ordinal);
        Assert.Equal(60, System.Text.Json.JsonDocument.Parse(full).RootElement.GetProperty("added").GetArrayLength());
        Assert.Equal(5, System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "result.json"))).RootElement
            .GetProperty("changes").GetProperty("added").GetArrayLength());
    }
}
