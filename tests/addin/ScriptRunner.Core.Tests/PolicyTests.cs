using System.Text.Json.Nodes;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Tests;

public sealed class ConfigLoaderTests
{
    [Fact]
    public void MissingFileGivesDefaults()
    {
        using var temp = new TempFolder();
        RunnerConfig config = new ConfigLoader(Path.Combine(temp.Path, "config.json")).Load(out string? error);
        Assert.Null(error);
        Assert.True(config.AllowInlineCode);
        Assert.Empty(config.AllowedScriptFolders);
        Assert.Equal(300, config.MaxRunSeconds);
        Assert.Equal(5000, config.MaxChangedElements);
        Assert.False(config.RequireDryRunBeforeCommit);
    }

    [Fact]
    public void ReadsAllKeysWithCommentsAndTrailingCommas()
    {
        using var temp = new TempFolder();
        string file = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(file, """
            {
              // locked-down example
              "allowInlineCode": false,
              "allowedScriptFolders": ["C:\\Scripts"],
              "blockedDocumentTitlePatterns": ["Reference Model*"],
              "maxRunSeconds": 600,
              "queueWaitSeconds": 30,
              "requireDryRunBeforeCommit": true,
              "maxChangedElements": 100,
              "maxMemoryGrowthMb": 512,
              "dialogAutoAnswers": { "TaskDialog_Some_Id": 2 },
            }
            """);
        RunnerConfig config = new ConfigLoader(file).Load(out string? error);
        Assert.Null(error);
        Assert.False(config.AllowInlineCode);
        Assert.Equal(["C:\\Scripts"], config.AllowedScriptFolders);
        Assert.Equal(600, config.MaxRunSeconds);
        Assert.True(config.RequireDryRunBeforeCommit);
        Assert.Equal(2, config.DialogAutoAnswers["TaskDialog_Some_Id"]);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"maxRunSecond\": 10}")]
    [InlineData("{\"maxRunSeconds\": 0}")]
    [InlineData("{\"allowedScriptFolders\": [\"relative\\\\folder\"]}")]
    public void InvalidFileIsReportedSpecifically(string content)
    {
        using var temp = new TempFolder();
        string file = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(file, content);
        new ConfigLoader(file).Load(out string? error);
        Assert.NotNull(error);
        Assert.Contains("config.json", error, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidConfigRejectsRunsThroughTheParserCaller()
    {
        using var temp = new TempFolder();
        string file = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(file, "{\"maxRunSeconds\": -1}");
        new ConfigLoader(file).Load(out string? error);
        Assert.Contains("maxRunSeconds", error, StringComparison.Ordinal);
    }
}

public sealed class TitlePatternTests
{
    [Theory]
    [InlineData("Reference Model*", "Reference Model_detached", true)]
    [InlineData("reference model*", "Reference Model", true)]
    [InlineData("*Client*", "Tower A - Client Issue", true)]
    [InlineData("Model ?", "Model B", true)]
    [InlineData("Model ?", "Model BC", false)]
    [InlineData("Reference Model*", "My Reference Model", false)]
    [InlineData("A(1)+[x]", "A(1)+[x]", true)]
    public void MatchesWildcardsIgnoringCase(string pattern, string title, bool expected) =>
        Assert.Equal(expected, TitlePattern.Matches(pattern, title));
}

public sealed class ScriptSourceResolverTests
{
    private static RunnerConfig Allowing(string folder) => new() { AllowedScriptFolders = [folder] };

    [Fact]
    public void InlineCodeIsAllowedByDefaultAndCanBeTurnedOff()
    {
        Assert.NotNull(ScriptSourceResolver.Resolve("OUT = 1", null, null, new RunnerConfig(), out _));
        Assert.Null(ScriptSourceResolver.Resolve("OUT = 1", null, null, new RunnerConfig { AllowInlineCode = false }, out string? why));
        Assert.Contains("allowInlineCode", why, StringComparison.Ordinal);
    }

    [Fact]
    public void ScriptInsideAllowedFolderIsLoadedWithHash()
    {
        using var temp = new TempFolder();
        string script = Path.Combine(temp.Path, "report.py");
        File.WriteAllText(script, "OUT = 42\n");
        ScriptSource? source = ScriptSourceResolver.Resolve(null, script, null, Allowing(temp.Path), out string? why);
        Assert.Null(why);
        Assert.Equal("OUT = 42\n", source!.Code);
        Assert.Equal("report.py", source.ScriptName);
        Assert.Equal(64, source.Sha256.Length);
    }

    [Fact]
    public void DotDotCannotEscapeTheAllowedFolder()
    {
        using var temp = new TempFolder();
        string allowed = Path.Combine(temp.Path, "allowed");
        Directory.CreateDirectory(allowed);
        File.WriteAllText(Path.Combine(temp.Path, "secret.py"), "OUT = 1\n");
        string sneaky = Path.Combine(allowed, "..", "secret.py");
        Assert.Null(ScriptSourceResolver.Resolve(null, sneaky, null, Allowing(allowed), out string? why));
        Assert.Contains("outside the allowed script folders", why, StringComparison.Ordinal);
    }

    [Fact]
    public void SiblingFolderWithSamePrefixIsNotAllowed()
    {
        using var temp = new TempFolder();
        string allowed = Path.Combine(temp.Path, "Scripts");
        string sibling = Path.Combine(temp.Path, "ScriptsEvil");
        Directory.CreateDirectory(allowed);
        Directory.CreateDirectory(sibling);
        File.WriteAllText(Path.Combine(sibling, "x.py"), "OUT = 1\n");
        Assert.Null(ScriptSourceResolver.Resolve(null, Path.Combine(sibling, "x.py"), null, Allowing(allowed), out _));
    }

    [Theory]
    [InlineData("report.txt", "Only .py files")]
    [InlineData("missing.py", "not found")]
    public void OtherPathProblemsAreSpecific(string name, string expected)
    {
        using var temp = new TempFolder();
        File.WriteAllText(Path.Combine(temp.Path, "report.txt"), "x");
        Assert.Null(ScriptSourceResolver.Resolve(null, Path.Combine(temp.Path, name), null, Allowing(temp.Path), out string? why));
        Assert.Contains(expected, why, StringComparison.Ordinal);
    }

    [Fact]
    public void RelativePathAndEmptyFolderListAreRefused()
    {
        Assert.Null(ScriptSourceResolver.Resolve(null, "report.py", null, Allowing("C:\\Scripts"), out string? relative));
        Assert.Contains("full path", relative, StringComparison.Ordinal);
        Assert.Null(ScriptSourceResolver.Resolve(null, "C:\\Scripts\\report.py", null, new RunnerConfig(), out string? none));
        Assert.Contains("allowedScriptFolders is empty", none, StringComparison.Ordinal);
    }
}

public sealed class DryRunRegistryTests
{
    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void CommitNeedsSameScriptInputsAndDocumentWithinThirtyMinutes()
    {
        var clock = new FakeClock();
        var registry = new DryRunRegistry(clock);
        string key = DryRunRegistry.Key("abc", new JsonArray(1, "x"), @"C:\m.rvt");
        Assert.False(registry.HasRecent(key));
        registry.Record(key);
        Assert.True(registry.HasRecent(key));
        Assert.False(registry.HasRecent(DryRunRegistry.Key("abc", new JsonArray(2, "x"), @"C:\m.rvt")));
        Assert.False(registry.HasRecent(DryRunRegistry.Key("abd", new JsonArray(1, "x"), @"C:\m.rvt")));
        Assert.False(registry.HasRecent(DryRunRegistry.Key("abc", new JsonArray(1, "x"), @"C:\other.rvt")));
        clock.Now = clock.Now.AddMinutes(31);
        Assert.False(registry.HasRecent(key));
    }
}

public sealed class ParserPolicyTests
{
    [Fact]
    public void TimeoutAboveConfigLimitIsLoweredWithANote()
    {
        var parameters = new JsonObject { ["code"] = "OUT = 1", ["mode"] = "dry_run", ["timeout_s"] = 900 };
        RunRequest request = RunRequestParser.Parse(parameters, "r", new RunnerConfig { MaxRunSeconds = 600 }, out string? why)!;
        Assert.Null(why);
        Assert.Equal(600, request.TimeoutSeconds);
        Assert.Contains(request.ScanWarnings, n => n.Contains("maxRunSeconds: 600", StringComparison.Ordinal));
    }

    [Fact]
    public void DefaultTimeoutFollowsALowerConfigLimit()
    {
        var parameters = new JsonObject { ["code"] = "OUT = 1", ["mode"] = "dry_run" };
        RunRequest request = RunRequestParser.Parse(parameters, "r", new RunnerConfig { MaxRunSeconds = 60 }, out _)!;
        Assert.Equal(60, request.TimeoutSeconds);
    }

    [Fact]
    public void PolicyTravelsWithTheRequest()
    {
        var config = new RunnerConfig { BlockedDocumentTitlePatterns = ["Client*"], RequireDryRunBeforeCommit = true, MaxChangedElements = 7 };
        RunRequest request = RunRequestParser.Parse(new JsonObject { ["code"] = "OUT = 1", ["mode"] = "commit" }, "r", config, out _)!;
        Assert.Equal(["Client*"], request.Policy.BlockedDocumentTitlePatterns);
        Assert.True(request.Policy.RequireDryRunBeforeCommit);
        Assert.Equal(7, request.Policy.MaxChangedElements);
        Assert.Equal(ScriptSourceResolver.Hash("OUT = 1"), request.ScriptSha256);
    }
}

public sealed class ModelWorkPresetTests
{
    [Fact]
    public void ThePresetShippedInDocsLoadsAndRequiresADryRun()
    {
        string repo = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repo, "ScriptRunner.slnx")))
        {
            repo = Path.GetDirectoryName(repo)!;
        }

        var loader = new ConfigLoader(Path.Combine(repo, "docs", "config.model-work.json"));
        RunnerConfig config = loader.Load(out string? error);
        Assert.Null(error);
        Assert.True(config.RequireDryRunBeforeCommit);
        Assert.Equal(1500, config.MaxChangedElements);
    }
}
