using System.Text.Json.Nodes;
using ScriptRunner.Core.Protocol;
using ScriptRunner.Core.Security;

namespace ScriptRunner.Core.Tests;

public sealed class RequestRouterTests
{
    private readonly TokenProvider _token = new();
    private readonly ListLogger _logger = new();
    private readonly EchoMethod _echo = new();

    private RequestRouter Router() => new(_token, [_echo, new ThrowingMethod()], _logger);

    private static JsonObject Parse(string response) => (JsonObject)JsonNode.Parse(response)!;

    private static string Request(string method, string? token, string extraParams = "") =>
        "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"" + method + "\",\"params\":{"
        + (token is null ? string.Empty : "\"auth\":\"" + token + "\"")
        + (token is not null && extraParams.Length > 0 ? "," : string.Empty) + extraParams + "}}";

    [Fact]
    public async Task RejectsMissingToken()
    {
        JsonObject response = Parse(await Router().HandleAsync(Request("echo", null), CancellationToken.None));
        Assert.Equal(JsonRpcErrorCodes.Unauthorized, (int)response["error"]!["code"]!);
        Assert.Equal(7, (int)response["id"]!);
        Assert.Equal(0, _echo.Calls);
    }

    [Fact]
    public async Task RejectsWrongToken()
    {
        JsonObject response = Parse(await Router().HandleAsync(Request("echo", new TokenProvider().Token), CancellationToken.None));
        Assert.Equal(JsonRpcErrorCodes.Unauthorized, (int)response["error"]!["code"]!);
    }

    [Fact]
    public async Task DispatchesAndStripsTokenFromParams()
    {
        JsonObject response = Parse(await Router().HandleAsync(Request("echo", _token.Token, "\"x\":1"), CancellationToken.None));
        Assert.Equal(1, (int)response["result"]!["x"]!);
        Assert.Null(response["result"]!["auth"]);
        Assert.Equal("2.0", (string)response["jsonrpc"]!);
    }

    [Fact]
    public async Task UnauthorizedLogLineNeverContainsToken()
    {
        await Router().HandleAsync(Request("echo", "wrong-token-value"), CancellationToken.None);
        await Router().HandleAsync(Request("throws", _token.Token), CancellationToken.None);
        Assert.DoesNotContain(_logger.Lines, l => l.Contains(_token.Token, StringComparison.Ordinal));
        Assert.DoesNotContain(_logger.Lines, l => l.Contains("wrong-token-value", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("not json", JsonRpcErrorCodes.ParseError)]
    [InlineData("[1,2]", JsonRpcErrorCodes.InvalidRequest)]
    [InlineData("{\"jsonrpc\":\"1.0\",\"id\":1,\"method\":\"echo\"}", JsonRpcErrorCodes.InvalidRequest)]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":5}", JsonRpcErrorCodes.InvalidRequest)]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"echo\",\"params\":[1]}", JsonRpcErrorCodes.InvalidRequest)]
    public async Task RejectsMalformedRequests(string line, int expectedCode)
    {
        JsonObject response = Parse(await Router().HandleAsync(line, CancellationToken.None));
        Assert.Equal(expectedCode, (int)response["error"]!["code"]!);
    }

    [Fact]
    public async Task UnknownMethodListsAvailableMethods()
    {
        JsonObject response = Parse(await Router().HandleAsync(Request("nope", _token.Token), CancellationToken.None));
        Assert.Equal(JsonRpcErrorCodes.MethodNotFound, (int)response["error"]!["code"]!);
        Assert.Contains("echo", (string)response["error"]!["message"]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnexpectedExceptionBecomesInternalError()
    {
        JsonObject response = Parse(await Router().HandleAsync(Request("throws", _token.Token), CancellationToken.None));
        Assert.Equal(JsonRpcErrorCodes.InternalError, (int)response["error"]!["code"]!);
        Assert.Contains("boom", (string)response["error"]!["message"]!, StringComparison.Ordinal);
    }

    private sealed class EchoMethod : IRpcMethod
    {
        public int Calls { get; private set; }

        public string Name => "echo";

        public Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<JsonNode?>(parameters.DeepClone());
        }
    }

    private sealed class ThrowingMethod : IRpcMethod
    {
        public string Name => "throws";

        public Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");
    }
}
