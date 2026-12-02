using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace PursuitTimer.Live;

/// <summary>
/// Where and as which app to sign in to VeloTime: an OpenID Connect issuer (a Keycloak realm),
/// the public client id and the app's registered redirect URI.
/// </summary>
public sealed record VeloTimeSignInOptions(Uri Issuer, string ClientId, Uri RedirectUri)
{
    /// <summary>Keycloak's authorization endpoint for the realm.</summary>
    public Uri AuthorizationEndpoint => new($"{Issuer.AbsoluteUri.TrimEnd('/')}/protocol/openid-connect/auth");

    /// <summary>Keycloak's token endpoint for the realm.</summary>
    public Uri TokenEndpoint => new($"{Issuer.AbsoluteUri.TrimEnd('/')}/protocol/openid-connect/token");
}

/// <summary>A sign-in started in the browser: the URL to open and what to check the answer against.</summary>
public sealed record AuthorizationRequest(Uri Url, string State, string CodeVerifier);

/// <summary>
/// Tokens from VeloTime, and who they belong to. The rider id is the token's <c>sub</c>.
/// </summary>
public sealed record VeloTimeTokens(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    Guid RiderId,
    string Name);

/// <summary>VeloTime refused the sign-in or a refresh; the user must sign in again.</summary>
public class SignInRefusedException : Exception
{
    public SignInRefusedException(string message) : base(message)
    {
    }
}

/// <summary>
/// Signs a rider in to VeloTime with the Authorization Code flow and PKCE (S256), and refreshes
/// their tokens. Opening the browser is left to the app.
/// </summary>
public class VeloTimeSignIn
{
    /// <summary><c>offline_access</c> gives a refresh token that keeps the app signed in across days.</summary>
    public const string Scope = "openid offline_access";

    private readonly HttpClient _http;
    private readonly TimeProvider _time;

    public VeloTimeSignIn(VeloTimeSignInOptions options, HttpClient http, TimeProvider time = null)
    {
        Options = options;
        _http = http;
        _time = time ?? TimeProvider.System;
    }

    public VeloTimeSignInOptions Options { get; }

    /// <summary>A new sign-in request with a fresh state and code verifier.</summary>
    public AuthorizationRequest CreateAuthorizationRequest()
    {
        string state = RandomToken(16);
        string verifier = RandomToken(32);
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        string query = string.Join("&",
            Pair("response_type", "code"),
            Pair("client_id", Options.ClientId),
            Pair("redirect_uri", Options.RedirectUri.OriginalString),
            Pair("scope", Scope),
            Pair("state", state),
            Pair("code_challenge", challenge),
            Pair("code_challenge_method", "S256"));

        return new AuthorizationRequest(new Uri($"{Options.AuthorizationEndpoint}?{query}"), state, verifier);
    }

    /// <summary>
    /// Finishes a sign-in with the parameters the browser sent back to the redirect URI.
    /// </summary>
    public Task<VeloTimeTokens> CompleteAsync(AuthorizationRequest request, IReadOnlyDictionary<string, string> callback, CancellationToken cancellationToken)
    {
        if (callback.TryGetValue("error", out string error))
        {
            throw new SignInRefusedException(callback.TryGetValue("error_description", out string description) ? description : error);
        }
        if (!callback.TryGetValue("state", out string state) || state != request.State)
        {
            throw new SignInRefusedException("The sign-in answer does not match the request.");
        }
        if (!callback.TryGetValue("code", out string code) || string.IsNullOrEmpty(code))
        {
            throw new SignInRefusedException("The sign-in answer has no code.");
        }

        return RequestTokensAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = Options.ClientId,
            ["code"] = code,
            ["redirect_uri"] = Options.RedirectUri.OriginalString,
            ["code_verifier"] = request.CodeVerifier,
        }, null, cancellationToken);
    }

    /// <summary>New tokens for a refresh token. Keycloak may rotate the refresh token too.</summary>
    public Task<VeloTimeTokens> RefreshAsync(VeloTimeTokens tokens, CancellationToken cancellationToken)
    {
        return RequestTokensAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = Options.ClientId,
            ["refresh_token"] = tokens.RefreshToken,
        }, tokens, cancellationToken);
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("refresh_token")] string RefreshToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("id_token")] string IdToken);

    private async Task<VeloTimeTokens> RequestTokensAsync(Dictionary<string, string> form, VeloTimeTokens previous, CancellationToken cancellationToken)
    {
        using FormUrlEncodedContent content = new(form);
        using HttpResponseMessage response = await _http.PostAsync(Options.TokenEndpoint, content, cancellationToken);

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
        {
            // invalid_grant: the code was used or the refresh token expired or was revoked.
            throw new SignInRefusedException($"VeloTime refused the sign-in ({(int)response.StatusCode}).");
        }
        response.EnsureSuccessStatusCode();

        TokenResponse tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken)
            ?? throw new SignInRefusedException("VeloTime sent no tokens.");
        if (string.IsNullOrEmpty(tokens.AccessToken)) throw new SignInRefusedException("VeloTime sent no access token.");

        Dictionary<string, JsonElement> claims = ReadClaims(tokens.IdToken ?? tokens.AccessToken);
        Guid riderId = claims.TryGetValue("sub", out JsonElement sub) && Guid.TryParse(sub.GetString(), out Guid id)
            ? id
            : previous?.RiderId ?? Guid.Empty;
        string name = FirstClaim(claims, "name", "preferred_username") ?? previous?.Name ?? string.Empty;

        return new VeloTimeTokens(
            tokens.AccessToken,
            tokens.RefreshToken ?? previous?.RefreshToken,
            _time.GetUtcNow().AddSeconds(tokens.ExpiresIn),
            riderId,
            name);
    }

    /// <summary>
    /// The claims in a JWT's payload. The token came straight from the token endpoint over TLS,
    /// so it is read, not verified.
    /// </summary>
    internal static Dictionary<string, JsonElement> ReadClaims(string jwt)
    {
        string[] parts = jwt?.Split('.') ?? [];
        if (parts.Length < 2) return [];

        try
        {
            byte[] payload = FromBase64Url(parts[1]);
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(payload) ?? [];
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return [];
        }
    }

    private static string FirstClaim(Dictionary<string, JsonElement> claims, params string[] names)
    {
        foreach (string name in names)
        {
            if (claims.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                && value.GetString() is { Length: > 0 } text)
            {
                return text;
            }
        }
        return null;
    }

    private static string Pair(string key, string value) => $"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}";

    private static string RandomToken(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));

    internal static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        string padded = text.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }
}
