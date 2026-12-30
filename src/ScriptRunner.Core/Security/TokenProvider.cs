using System.Security.Cryptography;
using System.Text;

namespace ScriptRunner.Core.Security;

/// <summary>Creates the per-session access token and checks candidates in constant time.</summary>
public sealed class TokenProvider
{
    private const int TokenBytes = 32;
    private readonly byte[] _tokenUtf8;

    /// <summary>Initializes a new instance of the <see cref="TokenProvider"/> class with a fresh random token.</summary>
    public TokenProvider()
    {
        Token = Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));
        _tokenUtf8 = Encoding.UTF8.GetBytes(Token);
    }

    /// <summary>Gets the token (base64url, no padding). Never log this value.</summary>
    public string Token { get; }

    /// <summary>Checks a candidate token in constant time.</summary>
    /// <param name="candidate">The token sent by a client.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    public bool Matches(string? candidate)
    {
        if (candidate is null)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(_tokenUtf8, Encoding.UTF8.GetBytes(candidate));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
