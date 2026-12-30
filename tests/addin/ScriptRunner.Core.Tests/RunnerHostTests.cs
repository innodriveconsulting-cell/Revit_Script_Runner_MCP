using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Protocol;

namespace ScriptRunner.Core.Tests;

/// <summary>End to end over a real named pipe, with a fake Revit main thread.</summary>
public sealed class RunnerHostTests
{
    private static int NextFakePid() => Random.Shared.Next(2_000_000, 3_000_000);

    private static async Task<JsonObject> SendAsync(string pipePath, string line)
    {
        string name = pipePath[@"\\.\pipe\".Length..];
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
        await client.WriteAsync(bytes);
        await client.FlushAsync();
        var reader = new LineReader(client, 10 * 1024 * 1024);
        LineReadResult result = await reader.ReadLineAsync(CancellationToken.None);
        return (JsonObject)JsonNode.Parse(result.Line!)!;
    }

    private static string TokenFrom(string sessionFile)
    {
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(sessionFile));
        return json.RootElement.GetProperty("token").GetString()!;
    }

    [Fact]
    public async Task PingAndListDocumentsWorkOverThePipe()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = NextFakePid();
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start("Test Model");
        string token = TokenFrom(host.SessionFilePath!);
        string pipe = @"\\.\pipe\" + RunnerInfo.PipeName(pid);

        JsonObject ping = await SendAsync(pipe, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":{\"auth\":\"" + token + "\"}}");
        Assert.Equal(RunnerInfo.Version, (string)ping["result"]!["runnerVersion"]!);
        Assert.Equal("idle", (string)ping["result"]!["state"]!);

        JsonObject docs = await SendAsync(pipe, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"list_documents\",\"params\":{\"auth\":\"" + token + "\"}}");
        Assert.Equal("Test Model", (string)docs["result"]!["documents"]![0]!["title"]!);
    }

    [Fact]
    public async Task BadTokenIsRejectedOverThePipe()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = NextFakePid();
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);

        JsonObject response = await SendAsync(@"\\.\pipe\" + RunnerInfo.PipeName(pid), "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":{\"auth\":\"nope\"}}");
        Assert.Equal(JsonRpcErrorCodes.Unauthorized, (int)response["error"]!["code"]!);
    }

    [Fact]
    public async Task OversizedRequestIsRejected()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = NextFakePid();
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);

        string huge = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":{\"pad\":\"" + new string('x', RunnerInfo.MaxRequestBytes + 10) + "\"}}";
        JsonObject response = await SendAsync(@"\\.\pipe\" + RunnerInfo.PipeName(pid), huge);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, (int)response["error"]!["code"]!);
    }

    [Fact]
    public async Task ListDocumentsReportsBusyWhenMainThreadIsBlocked()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost(), paused: true);
        int pid = NextFakePid();
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);

        JsonObject response = await SendAsync(
            @"\\.\pipe\" + RunnerInfo.PipeName(pid),
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"list_documents\",\"params\":{\"auth\":\"" + token + "\",\"waitSeconds\":0.3}}");
        Assert.Equal(JsonRpcErrorCodes.RevitBusy, (int)response["error"]!["code"]!);
    }

    [Fact]
    public async Task SecondListenerOnSamePipeNameFails()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = NextFakePid();
        await using var first = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        first.Start(null);
        await using var second = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        Assert.ThrowsAny<Exception>(() => second.Start(null));
    }

    [Fact]
    public async Task StopDeletesSessionFileAndRestartRotatesToken()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = NextFakePid();
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string file = host.SessionFilePath!;
        string firstToken = TokenFrom(file);

        await host.StopAsync();
        Assert.False(File.Exists(file));
        Assert.False(host.IsRunning);

        host.Start(null);
        Assert.NotEqual(firstToken, TokenFrom(host.SessionFilePath!));
    }
}

/// <summary>run_script over the real pipe with a fake main thread.</summary>
public sealed class RunScriptOverPipeTests
{
    private static async Task<JsonObject> CallAsync(int pid, string token, string paramsJson)
    {
        using var client = new NamedPipeClientStream(".", RunnerInfo.PipeName(pid), PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        string line = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"run_script\",\"params\":{\"auth\":\"" + token + "\"," + paramsJson + "}}\n";
        await client.WriteAsync(Encoding.UTF8.GetBytes(line));
        LineReadResult result = await new LineReader(client, 10 * 1024 * 1024).ReadLineAsync(CancellationToken.None);
        return (JsonObject)JsonNode.Parse(result.Line!)!;
    }

    private static string TokenFrom(string sessionFile)
    {
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(sessionFile));
        return json.RootElement.GetProperty("token").GetString()!;
    }

    [Fact]
    public async Task RunsOnMainThreadAndWritesRunLog()
    {
        using var temp = new TempFolder();
        var fake = new FakeRevitHost();
        using var main = new FakeMainThread(fake);
        int pid = Random.Shared.Next(3_000_000, 4_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);

        JsonObject response = await CallAsync(pid, TokenFrom(host.SessionFilePath!), "\"code\":\"OUT = 1\",\"mode\":\"commit\",\"inputs\":[5]");
        JsonNode run = response["result"]!;
        Assert.Equal("success", (string)run["status"]!);
        Assert.True((bool)run["committed"]!);
        Assert.Equal(main.ThreadId, fake.MainThreadId);
        Assert.Equal(5, (int)fake.LastRequest!.Inputs[0]!);

        string folder = Directory.GetDirectories(Path.Combine(temp.Path, "runs")).Single();
        Assert.EndsWith((string)run["runId"]!, folder, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(folder, "result.json")));
    }

    [Fact]
    public async Task PathScriptsAreRejectedAndLogged()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = Random.Shared.Next(3_000_000, 4_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);

        JsonObject response = await CallAsync(pid, TokenFrom(host.SessionFilePath!), "\"path\":\"C:\\\\a.py\",\"mode\":\"dry_run\"");
        Assert.Equal("rejected", (string)response["result"]!["status"]!);
        Assert.Single(Directory.GetDirectories(Path.Combine(temp.Path, "runs")));
    }

    [Fact]
    public async Task BusyRevitGivesRejectedResult()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost(), paused: true);
        int pid = Random.Shared.Next(3_000_000, 4_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);

        JsonObject response = await CallAsync(pid, TokenFrom(host.SessionFilePath!), "\"code\":\"x\",\"mode\":\"dry_run\",\"queueWaitSeconds\":1");
        Assert.Equal("rejected", (string)response["result"]!["status"]!);
        Assert.Contains("Revit busy", response["result"]!["notes"]![0]!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedParamsAreInvalidParamsErrors()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = Random.Shared.Next(3_000_000, 4_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);

        JsonObject response = await CallAsync(pid, TokenFrom(host.SessionFilePath!), "\"code\":\"x\",\"mode\":\"maybe\"");
        Assert.Equal(JsonRpcErrorCodes.InvalidParams, (int)response["error"]!["code"]!);
    }
}

/// <summary>Config, path scripts and undo over the real pipe.</summary>
public sealed class PolicyOverPipeTests
{
    private static async Task<JsonObject> CallAsync(int pid, string token, string method, JsonObject parameters)
    {
        parameters["auth"] = token;
        using var client = new NamedPipeClientStream(".", RunnerInfo.PipeName(pid), PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        string line = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters }.ToJsonString() + "\n";
        await client.WriteAsync(Encoding.UTF8.GetBytes(line));
        LineReadResult result = await new LineReader(client, 10 * 1024 * 1024).ReadLineAsync(CancellationToken.None);
        return (JsonObject)JsonNode.Parse(result.Line!)!;
    }

    private static string TokenFrom(string sessionFile)
    {
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(sessionFile));
        return json.RootElement.GetProperty("token").GetString()!;
    }

    [Fact]
    public async Task PathScriptRunsOnlyFromAllowedFolderAndConfigAppliesWithoutRestart()
    {
        using var temp = new TempFolder();
        string scripts = Path.Combine(temp.Path, "scripts");
        Directory.CreateDirectory(scripts);
        string script = Path.Combine(scripts, "ok.py");
        File.WriteAllText(script, "OUT = 1\n");
        var fake = new FakeRevitHost();
        using var main = new FakeMainThread(fake);
        int pid = Random.Shared.Next(4_000_000, 5_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);

        JsonObject refused = await CallAsync(pid, token, "run_script", new JsonObject { ["path"] = script, ["mode"] = "dry_run" });
        Assert.Equal("rejected", (string)refused["result"]!["status"]!);

        File.WriteAllText(Path.Combine(temp.Path, "config.json"), new JsonObject { ["allowedScriptFolders"] = new JsonArray(scripts) }.ToJsonString());
        JsonObject accepted = await CallAsync(pid, token, "run_script", new JsonObject { ["path"] = script, ["mode"] = "dry_run" });
        Assert.Equal("success", (string)accepted["result"]!["status"]!);
        Assert.Equal("ok.py", fake.LastRequest!.ScriptName);

        string runId = (string)accepted["result"]!["runId"]!;
        string folder = Directory.GetDirectories(Path.Combine(temp.Path, "runs")).Single(d => d.EndsWith(runId, StringComparison.Ordinal));
        string request = File.ReadAllText(Path.Combine(folder, "request.json"));
        Assert.Contains("scriptSha256", request, StringComparison.Ordinal);
        Assert.Contains("resolvedPath", request, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UndoReportsRefusalAndConfirmation()
    {
        using var temp = new TempFolder();
        var fake = new FakeRevitHost();
        using var main = new FakeMainThread(fake);
        int pid = Random.Shared.Next(4_000_000, 5_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);

        JsonObject refused = await CallAsync(pid, token, "undo_last_commit", []);
        Assert.False((bool)refused["result"]!["undone"]!);

        fake.NextUndo = new Hosting.UndoOutcome(true, "undone", "abc123");
        JsonObject undone = await CallAsync(pid, token, "undo_last_commit", []);
        Assert.True((bool)undone["result"]!["undone"]!);
        Assert.Equal("abc123", (string)undone["result"]!["runId"]!);
    }

    [Fact]
    public async Task UndoCountUndoesOneAtATimeAndStopsAtTheFirstRefusal()
    {
        using var temp = new TempFolder();
        var fake = new FakeRevitHost();
        fake.UndoQueue.Enqueue(new Hosting.UndoOutcome(true, "undone b", "bbb"));
        fake.UndoQueue.Enqueue(new Hosting.UndoOutcome(true, "undone a", "aaa"));
        fake.UndoQueue.Enqueue(new Hosting.UndoOutcome(false, "changed after run zzz", "zzz"));
        using var main = new FakeMainThread(fake);
        int pid = Random.Shared.Next(4_000_000, 5_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);

        JsonObject result = (JsonObject)(await CallAsync(pid, token, "undo_last_commit", new JsonObject { ["count"] = 3 }))["result"]!;
        Assert.False((bool)result["undone"]!);
        Assert.Equal(2, (int)result["undoneCount"]!);
        Assert.Equal(["bbb", "aaa"], result["undoneRunIds"]!.AsArray().Select(n => (string)n!));
        Assert.Contains("Undid 2 of 3", (string)result["message"]!, StringComparison.Ordinal);
        Assert.Contains("changed after run zzz", (string)result["message"]!, StringComparison.Ordinal);

        JsonObject bad = await CallAsync(pid, token, "undo_last_commit", new JsonObject { ["count"] = 11 });
        Assert.Equal(Protocol.JsonRpcErrorCodes.InvalidParams, (int)bad["error"]!["code"]!);
    }

    [Fact]
    public async Task PingReportsUnsavedRunnerCommits()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        var state = new Hosting.RunnerState { UnsavedRunnerCommits = 3 };
        int pid = Random.Shared.Next(4_000_000, 5_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0", state);
        host.Start(null);
        JsonObject ping = await CallAsync(pid, TokenFrom(host.SessionFilePath!), "ping", []);
        Assert.Equal(3, (int)ping["result"]!["unsavedRunnerCommits"]!);
        Assert.Contains("model work", (string)ping["result"]!["configHint"]!, StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(temp.Path, "config.json"), "{\"requireDryRunBeforeCommit\": true}");
        JsonObject strict = await CallAsync(pid, TokenFrom(host.SessionFilePath!), "ping", []);
        Assert.Null(strict["result"]!["configHint"]);
    }

    [Fact]
    public async Task InvalidConfigRefusesRunsAndPingShowsWhy()
    {
        using var temp = new TempFolder();
        using var main = new FakeMainThread(new FakeRevitHost());
        int pid = Random.Shared.Next(4_000_000, 5_000_000);
        await using var host = new RunnerHost(new RunnerPaths(temp.Path), pid, "2027", main.Dispatcher, new ListLogger(), "FakeEngine 1.0");
        host.Start(null);
        string token = TokenFrom(host.SessionFilePath!);
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), "{ broken");

        JsonObject run = await CallAsync(pid, token, "run_script", new JsonObject { ["code"] = "OUT = 1", ["mode"] = "dry_run" });
        Assert.Equal("rejected", (string)run["result"]!["status"]!);
        JsonObject ping = await CallAsync(pid, token, "ping", []);
        Assert.Contains("invalid", (string)ping["result"]!["config"]!, StringComparison.Ordinal);
    }
}
