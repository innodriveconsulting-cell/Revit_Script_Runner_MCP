using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Protocol;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Tests;

public sealed class DryRunStoreTests
{
    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void KeepsACopyWithoutTheTokenAndExpiresAfterTheWindow()
    {
        var clock = new FakeClock();
        var store = new DryRunStore(clock);
        var parameters = new JsonObject { ["code"] = "OUT = 1", ["auth"] = "secret", ["inputs"] = new JsonArray(1) };
        store.Record("run1", parameters, "sha", "Model");
        parameters["code"] = "changed afterwards";

        Assert.True(store.TryGet("run1", out StoredDryRun? entry));
        Assert.Equal("OUT = 1", (string)entry!.Parameters["code"]!);
        Assert.Null(entry.Parameters["auth"]);
        entry.Parameters["mode"] = "commit";
        Assert.True(store.TryGet("run1", out StoredDryRun? again));
        Assert.Null(again!.Parameters["mode"]);

        clock.Now += DryRunRegistry.Window + TimeSpan.FromSeconds(1);
        Assert.False(store.TryGet("run1", out _));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void DropsTheOldestBeyondCapacity()
    {
        var clock = new FakeClock();
        var store = new DryRunStore(clock);
        for (int i = 0; i <= DryRunStore.Capacity; i++)
        {
            store.Record("run" + i, [], "sha", "Model");
            clock.Now += TimeSpan.FromSeconds(1);
        }

        Assert.Equal(DryRunStore.Capacity, store.Count);
        Assert.False(store.TryGet("run0", out _));
        Assert.True(store.TryGet("run" + DryRunStore.Capacity, out _));
    }
}

/// <summary>commit_dry_run over the real pipe with a fake Revit.</summary>
public sealed class CommitDryRunOverPipeTests
{
    private static async Task<JsonNode> CallAsync(int pid, string token, string method, JsonObject parameters)
    {
        parameters["auth"] = token;
        using var client = new NamedPipeClientStream(".", RunnerInfo.PipeName(pid), PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        string line = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters }.ToJsonString() + "\n";
        await client.WriteAsync(Encoding.UTF8.GetBytes(line));
        LineReadResult result = await new LineReader(client, 10 * 1024 * 1024).ReadLineAsync(CancellationToken.None);
        JsonObject response = (JsonObject)JsonNode.Parse(result.Line!)!;
        return response["result"] ?? response["error"]!;
    }

    private static string TokenFrom(string sessionFile)
    {
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(sessionFile));
        return json.RootElement.GetProperty("token").GetString()!;
    }

    [Fact]
    public async Task CommitsTheStoredRequestOnceAndOnlyAfterASuccessfulDryRun()
    {
        using var temp = new TempFolder();
        var fake = new FakeRevitHost();
        using var main = new FakeMainThread(fake);
        int pid = Random.Shared.Next(5_000_000, 6_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);

        JsonNode unknown = await CallAsync(pid, token, "commit_dry_run", new JsonObject { ["run_id"] = "nope" });
        Assert.Equal(RunStatus.Rejected, (string)unknown["status"]!);
        Assert.Equal(0, fake.RunCount);

        JsonNode dry = await CallAsync(pid, token, "run_script", new JsonObject { ["code"] = "OUT = IN[0]", ["mode"] = "dry_run", ["inputs"] = new JsonArray(7), ["timeout_s"] = 30 });
        string dryId = (string)dry["runId"]!;

        JsonNode commit = await CallAsync(pid, token, "commit_dry_run", new JsonObject { ["run_id"] = dryId });
        Assert.Equal(RunStatus.Success, (string)commit["status"]!);
        Assert.True((bool)commit["committed"]!);
        Assert.Equal(dryId, (string)commit["fromDryRun"]!);
        Assert.Equal(RunMode.Commit, fake.LastRequest!.Mode);
        Assert.Equal("OUT = IN[0]", fake.LastRequest.Code);
        Assert.Equal(7, (int)fake.LastRequest.Inputs[0]!);
        Assert.Equal(30, fake.LastRequest.TimeoutSeconds);
        Assert.Equal("Test Model", fake.LastRequest.DocumentTitle);

        JsonNode twice = await CallAsync(pid, token, "commit_dry_run", new JsonObject { ["run_id"] = dryId });
        Assert.Equal(RunStatus.Rejected, (string)twice["status"]!);

        string folder = Directory.GetDirectories(Path.Combine(temp.Path, "runs")).Single(d => d.EndsWith((string)commit["runId"]!, StringComparison.Ordinal));
        Assert.Contains(dryId, File.ReadAllText(Path.Combine(folder, "request.json")), StringComparison.Ordinal);
        Assert.Equal("OUT = IN[0]", File.ReadAllText(Path.Combine(folder, "script.py")));
    }

    [Fact]
    public async Task FailedDryRunsAreNotKept()
    {
        using var temp = new TempFolder();
        var fake = new FakeRevitHost { NextStatus = RunStatus.ScriptError };
        using var main = new FakeMainThread(fake);
        int pid = Random.Shared.Next(5_000_000, 6_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);

        JsonNode dry = await CallAsync(pid, token, "run_script", new JsonObject { ["code"] = "x", ["mode"] = "dry_run" });
        JsonNode commit = await CallAsync(pid, token, "commit_dry_run", new JsonObject { ["run_id"] = (string)dry["runId"]! });
        Assert.Equal(RunStatus.Rejected, (string)commit["status"]!);
        Assert.Equal(1, fake.RunCount);
    }

    [Fact]
    public async Task AChangedScriptFileIsRefused()
    {
        using var temp = new TempFolder();
        string scripts = Path.Combine(temp.Path, "scripts");
        Directory.CreateDirectory(scripts);
        string script = Path.Combine(scripts, "s.py");
        File.WriteAllText(script, "OUT = 1\n");
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), new JsonObject { ["allowedScriptFolders"] = new JsonArray(scripts) }.ToJsonString());
        var fake = new FakeRevitHost();
        using var main = new FakeMainThread(fake);
        int pid = Random.Shared.Next(5_000_000, 6_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);

        JsonNode dry = await CallAsync(pid, token, "run_script", new JsonObject { ["path"] = script, ["mode"] = "dry_run" });
        File.WriteAllText(script, "OUT = 2\n");
        JsonNode commit = await CallAsync(pid, token, "commit_dry_run", new JsonObject { ["run_id"] = (string)dry["runId"]! });
        Assert.Equal(RunStatus.Rejected, (string)commit["status"]!);
        Assert.Contains("changed since dry run", commit["notes"]![0]!.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, fake.RunCount);
    }

    [Fact]
    public async Task MissingRunIdIsAnInvalidParamsError()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = Random.Shared.Next(5_000_000, 6_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);

        JsonNode error = await CallAsync(pid, TokenFrom(host.SessionFilePath!), "commit_dry_run", []);
        Assert.Equal(JsonRpcErrorCodes.InvalidParams, (int)error["code"]!);
    }
}
