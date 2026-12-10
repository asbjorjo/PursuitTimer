using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PursuitTimer.Live;

/// <summary>Keeps the signed-in tokens between launches; the app backs it with secure storage.</summary>
public interface ITokenStore
{
    Task<string> ReadAsync();
    Task WriteAsync(string value);
    void Clear();
}

/// <summary>
/// The signed-in VeloTime account: holds its tokens, saves them, and refreshes the access token
/// shortly before it expires (they last 5 minutes).
/// </summary>
public class VeloTimeAccount : IAccessTokenProvider
{
    /// <summary>Refresh this long before the access token expires.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    private readonly VeloTimeSignIn _signIn;
    private readonly ITokenStore _store;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private VeloTimeTokens _tokens;
    private bool _loaded;

    public VeloTimeAccount(VeloTimeSignIn signIn, ITokenStore store, TimeProvider time = null)
    {
        _signIn = signIn;
        _store = store;
        _time = time ?? TimeProvider.System;
    }

    public VeloTimeSignIn SignIn => _signIn;

    /// <summary>The signed-in rider, or null.</summary>
    public VeloTimeTokens Tokens => _tokens;

    public bool IsSignedIn => _tokens is not null;

    /// <summary>Signed in or out, including a refresh VeloTime refused.</summary>
    public event EventHandler SignedInChanged;

    /// <summary>Reads saved tokens, once.</summary>
    public async Task LoadAsync()
    {
        if (_loaded) return;

        await _lock.WaitAsync();
        try
        {
            if (_loaded) return;
            _loaded = true;

            string saved = await _store.ReadAsync();
            if (string.IsNullOrEmpty(saved)) return;

            try
            {
                _tokens = JsonSerializer.Deserialize<VeloTimeTokens>(saved);
            }
            catch (JsonException)
            {
                _store.Clear();
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Keeps the tokens of a finished sign-in.</summary>
    public async Task SetTokensAsync(VeloTimeTokens tokens)
    {
        await _lock.WaitAsync();
        try
        {
            _loaded = true;
            _tokens = tokens;
            await _store.WriteAsync(JsonSerializer.Serialize(tokens));
        }
        finally
        {
            _lock.Release();
        }
        SignedInChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SignOut()
    {
        bool was = _tokens is not null;
        _tokens = null;
        _loaded = true;
        _store.Clear();
        if (was) SignedInChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// A current access token. Throws <see cref="LiveFeedException"/> with 401 when signed out or
    /// when VeloTime refuses the refresh (which also signs out).
    /// </summary>
    public async ValueTask<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        await LoadAsync();

        bool refused = false;
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_tokens is null) throw new LiveFeedException(HttpStatusCode.Unauthorized);

            if (_tokens.ExpiresAt - _time.GetUtcNow() > RefreshMargin) return _tokens.AccessToken;

            try
            {
                _tokens = await _signIn.RefreshAsync(_tokens, cancellationToken);
                await _store.WriteAsync(JsonSerializer.Serialize(_tokens));
                return _tokens.AccessToken;
            }
            catch (SignInRefusedException)
            {
                _tokens = null;
                _store.Clear();
                refused = true;
            }
        }
        finally
        {
            _lock.Release();
        }

        if (refused) SignedInChanged?.Invoke(this, EventArgs.Empty);
        throw new LiveFeedException(HttpStatusCode.Unauthorized);
    }
}
