using ScriptRunner.Core.Security;

namespace ScriptRunner.Core.Tests;

public sealed class TokenProviderTests
{
    [Fact]
    public void TokenIs32BytesBase64Url()
    {
        var provider = new TokenProvider();
        Assert.Equal(43, provider.Token.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", provider.Token);
    }

    [Fact]
    public void TokensAreUnique() => Assert.NotEqual(new TokenProvider().Token, new TokenProvider().Token);

    [Fact]
    public void MatchesOnlyTheExactToken()
    {
        var provider = new TokenProvider();
        Assert.True(provider.Matches(provider.Token));
        Assert.False(provider.Matches(null));
        Assert.False(provider.Matches(string.Empty));
        Assert.False(provider.Matches(provider.Token + "x"));
        Assert.False(provider.Matches(new TokenProvider().Token));
    }
}
