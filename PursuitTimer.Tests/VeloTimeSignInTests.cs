using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using PursuitTimer.Live;
using static PursuitTimer.Tests.LiveTestData;

namespace PursuitTimer.Tests;

public class VeloTimeSignInTests
{
    private static readonly VeloTimeSignInOptions Options = new(
        new Uri("https://auth.example.test/realms/velotime"), "velotime-apps", new Uri("me.veloti.pursuittimer://auth"));

    internal static string Jwt(object claims) =>
        $"e30.{VeloTimeSignIn.Base64Url(JsonSerializer.SerializeToUtf8Bytes(claims))}.sig";

    internal static HttpResponseMessage TokenResponse(string access = "access-1", string refresh = "refresh-1", int expiresIn = 300, object claims = null) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["access_token"] = access,
                ["refresh_token"] = refresh,
                ["expires_in"] = expiresIn,
                ["id_token"] = Jwt(claims ?? new { sub = Rider, name = "Kari Nordmann" }),
            })),
        };

    private static (VeloTimeSignIn, QueueHandler, FakeTimeProvider) SignIn()
    {
        QueueHandler handler = new();
        FakeTimeProvider time = new(T0);
        return (new VeloTimeSignIn(Options, new HttpClient(handler), time), handler, time);
    }

    private static Dictionary<string, string> Query(Uri url) =>
        url.Query.TrimStart('?').Split('&')
            .Select(x => x.Split('=', 2))
            .ToDictionary(x => Uri.UnescapeDataString(x[0]), x => Uri.UnescapeDataString(x[1]));

    [Fact]
    public void AuthorizationRequest_UsesPkceS256()
    {
        (VeloTimeSignIn signIn, _, _) = SignIn();

        AuthorizationRequest request = signIn.CreateAuthorizationRequest();
        Dictionary<string, string> query = Query(request.Url);

        Assert.Equal("https://auth.example.test/realms/velotime/protocol/openid-connect/auth", request.Url.GetLeftPart(UriPartial.Path));
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("velotime-apps", query["client_id"]);
        Assert.Equal("me.veloti.pursuittimer://auth", query["redirect_uri"]);
        Assert.Equal("openid offline_access", query["scope"]);
        Assert.Equal(request.State, query["state"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(VeloTimeSignIn.Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(request.CodeVerifier))), query["code_challenge"]);
        Assert.InRange(request.CodeVerifier.Length, 43, 128);
    }

    [Fact]
    public void AuthorizationRequests_AreFresh()
    {
        (VeloTimeSignIn signIn, _, _) = SignIn();

        AuthorizationRequest a = signIn.CreateAuthorizationRequest();
        AuthorizationRequest b = signIn.CreateAuthorizationRequest();

        Assert.NotEqual(a.State, b.State);
        Assert.NotEqual(a.CodeVerifier, b.CodeVerifier);
    }

    [Fact]
    public async Task Complete_ExchangesTheCode()
    {
        (VeloTimeSignIn signIn, QueueHandler handler, _) = SignIn();
        handler.Then(TokenResponse());
        AuthorizationRequest request = signIn.CreateAuthorizationRequest();

        VeloTimeTokens tokens = await signIn.CompleteAsync(request,
            new Dictionary<string, string> { ["code"] = "the-code", ["state"] = request.State }, TestContext.Current.CancellationToken);

        Assert.Equal(new VeloTimeTokens("access-1", "refresh-1", T0.AddMinutes(5), Rider, "Kari Nordmann"), tokens);
        HttpRequestMessage post = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, post.Method);
        Assert.Equal("https://auth.example.test/realms/velotime/protocol/openid-connect/token", post.RequestUri.ToString());
        string form = handler.Bodies[0];
        Assert.Contains("grant_type=authorization_code", form);
        Assert.Contains("code=the-code", form);
        Assert.Contains($"code_verifier={request.CodeVerifier}", form);
        Assert.Contains("client_id=velotime-apps", form);
    }

    [Fact]
    public async Task Complete_RejectsAnotherState()
    {
        (VeloTimeSignIn signIn, QueueHandler handler, _) = SignIn();
        AuthorizationRequest request = signIn.CreateAuthorizationRequest();

        await Assert.ThrowsAsync<SignInRefusedException>(() => signIn.CompleteAsync(request,
            new Dictionary<string, string> { ["code"] = "the-code", ["state"] = "forged" }, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Complete_ReportsAnError()
    {
        (VeloTimeSignIn signIn, _, _) = SignIn();
        AuthorizationRequest request = signIn.CreateAuthorizationRequest();

        SignInRefusedException e = await Assert.ThrowsAsync<SignInRefusedException>(() => signIn.CompleteAsync(request,
            new Dictionary<string, string> { ["error"] = "access_denied", ["error_description"] = "Consent refused" }, TestContext.Current.CancellationToken));
        Assert.Equal("Consent refused", e.Message);
    }

    [Fact]
    public async Task Refresh_KeepsWhoAndTheOldRefreshTokenWhenNoneComes()
    {
        (VeloTimeSignIn signIn, QueueHandler handler, FakeTimeProvider time) = SignIn();
        handler.Then(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"access_token":"not-a-jwt","expires_in":300}"""),
        });
        time.Advance(TimeSpan.FromMinutes(10));

        VeloTimeTokens tokens = await signIn.RefreshAsync(new VeloTimeTokens("old", "refresh-1", T0, Rider, "Kari"), TestContext.Current.CancellationToken);

        Assert.Equal(new VeloTimeTokens("not-a-jwt", "refresh-1", T0.AddMinutes(15), Rider, "Kari"), tokens);
        Assert.Contains("grant_type=refresh_token", handler.Bodies[0]);
    }

    [Fact]
    public async Task Refresh_RefusedThrows()
    {
        (VeloTimeSignIn signIn, QueueHandler handler, _) = SignIn();
        handler.Then(Status(HttpStatusCode.BadRequest));

        await Assert.ThrowsAsync<SignInRefusedException>(() =>
            signIn.RefreshAsync(new VeloTimeTokens("old", "expired", T0, Rider, "Kari"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Name_FallsBackToUserName()
    {
        Dictionary<string, JsonElement> claims = VeloTimeSignIn.ReadClaims(Jwt(new { sub = Rider, preferred_username = "kari" }));

        Assert.Equal("kari", claims["preferred_username"].GetString());
        Assert.Empty(VeloTimeSignIn.ReadClaims("garbage"));
        Assert.Empty(VeloTimeSignIn.ReadClaims("a.!!!.c"));
    }
}

public class VeloTimeAccountTests
{
    private sealed class MemoryTokens : ITokenStore
    {
        public string Value { get; set; }
        public Task<string> ReadAsync() => Task.FromResult(Value);
        public Task WriteAsync(string value) { Value = value; return Task.CompletedTask; }
        public void Clear() => Value = null;
    }

    private static (VeloTimeAccount, QueueHandler, MemoryTokens, FakeTimeProvider) Account()
    {
        QueueHandler handler = new();
        FakeTimeProvider time = new(T0);
        MemoryTokens store = new();
        VeloTimeSignIn signIn = new(new VeloTimeSignInOptions(new Uri("https://auth.example.test/realms/velotime"), "velotime-apps",
            new Uri("me.veloti.pursuittimer://auth")), new HttpClient(handler), time);
        return (new VeloTimeAccount(signIn, store, time), handler, store, time);
    }

    [Fact]
    public async Task SignedOut_Is401()
    {
        (VeloTimeAccount account, _, _, _) = Account();

        LiveFeedException e = await Assert.ThrowsAsync<LiveFeedException>(async () => await account.GetAccessTokenAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.Unauthorized, e.StatusCode);
        Assert.False(account.IsSignedIn);
    }

    [Fact]
    public async Task FreshToken_IsUsedAsIs()
    {
        (VeloTimeAccount account, QueueHandler handler, MemoryTokens store, _) = Account();
        await account.SetTokensAsync(new VeloTimeTokens("access-1", "refresh-1", T0.AddMinutes(5), Rider, "Kari"));

        Assert.Equal("access-1", await account.GetAccessTokenAsync(TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
        Assert.Contains("access-1", store.Value);
    }

    [Fact]
    public async Task ExpiringToken_IsRefreshedAndSaved()
    {
        (VeloTimeAccount account, QueueHandler handler, MemoryTokens store, FakeTimeProvider time) = Account();
        await account.SetTokensAsync(new VeloTimeTokens("access-1", "refresh-1", T0.AddMinutes(5), Rider, "Kari"));
        handler.Then(VeloTimeSignInTests.TokenResponse("access-2", "refresh-2"));
        time.Advance(TimeSpan.FromMinutes(4.5));

        Assert.Equal("access-2", await account.GetAccessTokenAsync(TestContext.Current.CancellationToken));
        Assert.Contains("refresh-2", store.Value);
    }

    [Fact]
    public async Task RefusedRefresh_SignsOut()
    {
        (VeloTimeAccount account, QueueHandler handler, MemoryTokens store, FakeTimeProvider time) = Account();
        await account.SetTokensAsync(new VeloTimeTokens("access-1", "refresh-1", T0.AddMinutes(5), Rider, "Kari"));
        int changes = 0;
        account.SignedInChanged += (_, _) => changes++;
        handler.Then(Status(HttpStatusCode.BadRequest));
        time.Advance(TimeSpan.FromMinutes(10));

        await Assert.ThrowsAsync<LiveFeedException>(async () => await account.GetAccessTokenAsync(TestContext.Current.CancellationToken));

        Assert.False(account.IsSignedIn);
        Assert.Null(store.Value);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task SavedTokens_AreLoaded()
    {
        (VeloTimeAccount first, _, MemoryTokens store, FakeTimeProvider time) = Account();
        await first.SetTokensAsync(new VeloTimeTokens("access-1", "refresh-1", T0.AddMinutes(5), Rider, "Kari"));

        VeloTimeAccount second = new(first.SignIn, store, time);
        await second.LoadAsync();

        Assert.Equal(Rider, second.Tokens.RiderId);
        Assert.Equal("Kari", second.Tokens.Name);
    }

    [Fact]
    public async Task BrokenSave_IsCleared()
    {
        (VeloTimeAccount account, _, MemoryTokens store, _) = Account();
        store.Value = "{not json";

        await account.LoadAsync();

        Assert.False(account.IsSignedIn);
        Assert.Null(store.Value);
    }

    [Fact]
    public async Task SignOut_ClearsTokens()
    {
        (VeloTimeAccount account, _, MemoryTokens store, _) = Account();
        await account.SetTokensAsync(new VeloTimeTokens("access-1", "refresh-1", T0.AddMinutes(5), Rider, "Kari"));

        account.SignOut();

        Assert.False(account.IsSignedIn);
        Assert.Null(store.Value);
    }
}
