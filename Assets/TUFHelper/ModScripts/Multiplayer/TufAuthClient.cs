using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace TUFHelper.Multiplayer
{

internal sealed class TufAuthResult
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public long ExpiresAtUnix { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Handle { get; set; } = string.Empty;
    public string PlayerId { get; set; } = string.Empty;
    public string AvatarUrl { get; set; } = string.Empty;
}

internal static class TufAuthClient
{
    private const string BaseUrl = "https://api.tuforums.com";
    private const string ClientId = "2301070d5d7ddf424f05fc5d36bf7829";
    private const string RedirectUri = "http://127.0.0.1:8765/callback";
    private const string Scope = "User.Read.Public";
    private const string ListenerPrefix = "http://127.0.0.1:8765/";
    private const int LoginTimeoutMilliseconds = 180000;

    public static async Task<TufAuthResult> LoginWithBrowserAsync(Action<string> openBrowser)
    {
        var metadata = await GetMetadataAsync();
        var verifier = CreateRandomValue(32);
        var state = CreateRandomValue(16);
        var challenge = CreateCodeChallenge(verifier);

        using var listener = new HttpListener();
        listener.Prefixes.Add(ListenerPrefix);
        try
        {
            listener.Start();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Could not open the local OAuth callback on port 8765: " + ex.Message);
        }

        var authorizationUrl = BuildAuthorizationUrl(metadata.AuthorizationEndpoint, state, challenge);
        openBrowser(authorizationUrl);

        HttpListenerContext context;
        var deadline = DateTime.UtcNow.AddMilliseconds(LoginTimeoutMilliseconds);
        while (true)
        {
            var callbackTask = listener.GetContextAsync();
            var remaining = Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds);
            if (await Task.WhenAny(callbackTask, Task.Delay(remaining)) != callbackTask)
                throw new TimeoutException("TUF authorization timed out.");
            context = await callbackTask;
            if (context.Request.Url.AbsolutePath == "/callback" && string.Equals(context.Request.QueryString["state"], state, StringComparison.Ordinal)) break;
            context.Response.StatusCode = 400;
            context.Response.Close();
        }

        var error = context.Request.QueryString["error"];
        var errorDescription = context.Request.QueryString["error_description"];
        var returnedState = context.Request.QueryString["state"];
        var code = context.Request.QueryString["code"];

        if (!string.IsNullOrWhiteSpace(error))
        {
            await WriteCallbackPageAsync(context.Response, false);
            throw new InvalidOperationException(FirstNonEmpty(errorDescription, error));
        }

        if (!string.Equals(state, returnedState, StringComparison.Ordinal))
        {
            await WriteCallbackPageAsync(context.Response, false);
            throw new InvalidOperationException("OAuth state verification failed.");
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            await WriteCallbackPageAsync(context.Response, false);
            throw new InvalidOperationException("The authorization server did not return a code.");
        }

        await WriteCallbackPageAsync(context.Response, true);
        var result = await ExchangeCodeAsync(metadata.TokenEndpoint, code, verifier);
        MergeProfile(result, await GetUserAsync(metadata.UserEndpoint, result.AccessToken));
        EnsureIdentity(result);
        return result;
    }

    public static async Task<TufAuthResult> RefreshAsync(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new InvalidOperationException("A refresh token is required.");
        }

        var metadata = await GetMetadataAsync();
        var values = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = ClientId
        };
        var result = ParseTokenResponse(await PostFormAsync(metadata.TokenEndpoint, values));
        result.RefreshToken = FirstNonEmpty(result.RefreshToken, refreshToken);
        MergeProfile(result, await GetUserAsync(metadata.UserEndpoint, result.AccessToken));
        EnsureIdentity(result);
        return result;
    }

    public static async Task<TufAuthResult> ValidateAccessTokenAsync(string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("An access token is required.");
        }

        var metadata = await GetMetadataAsync();
        var result = new TufAuthResult { AccessToken = accessToken.Trim() };
        MergeProfile(result, await GetUserAsync(metadata.UserEndpoint, result.AccessToken));
        EnsureIdentity(result);
        return result;
    }

    public static async Task RevokeAsync(string accessToken, string refreshToken)
    {
        var metadata = await GetMetadataAsync();
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            await TryRevokeAsync(metadata.RevocationEndpoint, accessToken);
        }

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            await TryRevokeAsync(metadata.RevocationEndpoint, refreshToken);
        }
    }

    public static bool IsExpired(long expiresAtUnix, int clockSkewSeconds = 60)
    {
        return expiresAtUnix > 0 && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= expiresAtUnix - clockSkewSeconds;
    }

    public static string NormalizeAvatarUrl(string avatarUrl)
    {
        var trimmed = avatarUrl?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return "https:" + trimmed;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var absoluteUri))
        {
            return absoluteUri.ToString();
        }

        return trimmed.StartsWith("/", StringComparison.Ordinal)
            ? "https://tuforums.com" + trimmed
            : "https://tuforums.com/" + trimmed.TrimStart('/');
    }

    private static async Task<OAuthMetadata> GetMetadataAsync()
    {
        try
        {
            var request = CreateRequest(BaseUrl + "/.well-known/oauth-authorization-server", "GET");
            using var response = (HttpWebResponse)await request.GetResponseAsync();
            var json = JObject.Parse(await ReadResponseAsync(response));
            return new OAuthMetadata
            {
                AuthorizationEndpoint = FirstNonEmpty(json.Value<string>("authorization_endpoint"), BaseUrl + "/oauth/authorize"),
                TokenEndpoint = FirstNonEmpty(json.Value<string>("token_endpoint"), BaseUrl + "/oauth/token"),
                RevocationEndpoint = FirstNonEmpty(json.Value<string>("revocation_endpoint"), BaseUrl + "/oauth/revoke"),
                UserEndpoint = FirstNonEmpty(json.Value<string>("userinfo_endpoint"), json.Value<string>("resource_user_endpoint"), BaseUrl + "/oauth/resource/user")
            };
        }
        catch
        {
            return new OAuthMetadata
            {
                AuthorizationEndpoint = BaseUrl + "/oauth/authorize",
                TokenEndpoint = BaseUrl + "/oauth/token",
                RevocationEndpoint = BaseUrl + "/oauth/revoke",
                UserEndpoint = BaseUrl + "/oauth/resource/user"
            };
        }
    }

    private static string BuildAuthorizationUrl(string endpoint, string state, string challenge)
    {
        var values = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = ClientId,
            ["redirect_uri"] = RedirectUri,
            ["scope"] = Scope,
            ["state"] = state,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256"
        };
        return endpoint + (endpoint.Contains("?", StringComparison.Ordinal) ? "&" : "?") + EncodeForm(values);
    }

    private static async Task<TufAuthResult> ExchangeCodeAsync(string tokenEndpoint, string code, string verifier)
    {
        var values = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["client_id"] = ClientId,
            ["code_verifier"] = verifier
        };
        return ParseTokenResponse(await PostFormAsync(tokenEndpoint, values));
    }

    private static TufAuthResult ParseTokenResponse(string responseText)
    {
        var json = JObject.Parse(responseText);
        var accessToken = FirstNonEmpty(json.Value<string>("access_token"), json.Value<string>("accessToken"));
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("The authorization server did not return an access token.");
        }

        var expiresIn = json.Value<long?>("expires_in") ?? json.Value<long?>("expiresIn") ?? 3600;
        return new TufAuthResult
        {
            AccessToken = accessToken,
            RefreshToken = FirstNonEmpty(json.Value<string>("refresh_token"), json.Value<string>("refreshToken")),
            ExpiresAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + Math.Max(0, expiresIn),
            SessionId = FirstNonEmpty(json.Value<string>("session_id"), json.Value<string>("sessionId"))
        };
    }

    private static async Task<JObject> GetUserAsync(string endpoint, string accessToken)
    {
        try
        {
            var request = CreateRequest(endpoint, "GET");
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
            using var response = (HttpWebResponse)await request.GetResponseAsync();
            var text = await ReadResponseAsync(response);
            return string.IsNullOrWhiteSpace(text) ? new JObject() : JObject.Parse(text);
        }
        catch (WebException ex)
        {
            throw new InvalidOperationException(ReadApiErrorMessage(ex));
        }
    }

    private static async Task<string> PostFormAsync(string endpoint, Dictionary<string, string> values)
    {
        var request = CreateRequest(endpoint, "POST");
        request.ContentType = "application/x-www-form-urlencoded";
        var bytes = Encoding.UTF8.GetBytes(EncodeForm(values));
        request.ContentLength = bytes.Length;
        using (var stream = await request.GetRequestStreamAsync())
        {
            await stream.WriteAsync(bytes, 0, bytes.Length);
        }

        try
        {
            using var response = (HttpWebResponse)await request.GetResponseAsync();
            return await ReadResponseAsync(response);
        }
        catch (WebException ex)
        {
            throw new InvalidOperationException(ReadApiErrorMessage(ex));
        }
    }

    private static async Task TryRevokeAsync(string endpoint, string token)
    {
        try
        {
            await PostFormAsync(endpoint, new Dictionary<string, string>
            {
                ["token"] = token,
                ["client_id"] = ClientId
            });
        }
        catch
        {
        }
    }

    private static HttpWebRequest CreateRequest(string url, string method)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = method;
        request.Accept = "application/json";
        request.Timeout = 15000;
        request.ReadWriteTimeout = 15000;
        return request;
    }

    private static async Task WriteCallbackPageAsync(HttpListenerResponse response, bool success)
    {
        var title = success ? "TUF login complete" : "TUF login failed";
        var message = success ? "You can return to A Dance of Fire and Ice." : "Return to the game and try again.";
        var html = "<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>" + title + "</title><style>body{margin:0;background:#11111a;color:#f4f1fa;font:16px Arial,sans-serif;display:grid;place-items:center;min-height:100vh}.box{padding:36px 42px;border:1px solid #373249;border-radius:12px;background:#181724;text-align:center}h1{margin:0 0 12px;font-size:28px}p{margin:0;color:#bcb6c9}</style></head><body><main class=\"box\"><h1>" + title + "</h1><p>" + message + "</p></main></body></html>";
        var bytes = Encoding.UTF8.GetBytes(html);
        response.StatusCode = 200;
        response.ContentType = "text/html; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
        response.Close();
    }

    private static string CreateRandomValue(int byteCount)
    {
        var bytes = new byte[byteCount];
        using var random = RandomNumberGenerator.Create();
        random.GetBytes(bytes);
        return Base64Url(bytes);
    }

    private static string CreateCodeChallenge(string verifier)
    {
        using var sha256 = SHA256.Create();
        return Base64Url(sha256.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
    }

    private static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string EncodeForm(Dictionary<string, string> values)
    {
        var parts = new List<string>();
        foreach (var pair in values)
        {
            parts.Add(Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value ?? string.Empty));
        }
        return string.Join("&", parts);
    }

    private static async Task<string> ReadResponseAsync(HttpWebResponse response)
    {
        using var stream = response.GetResponseStream();
        if (stream == null)
        {
            return string.Empty;
        }
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private static void MergeProfile(TufAuthResult result, JObject json)
    {
        var user = json["user"] as JObject ?? json["data"] as JObject ?? json;
        result.UserId = FirstNonEmpty(result.UserId, user.Value<string>("id"), user.Value<string>("userId"), user.Value<string>("sub"));
        result.Username = FirstNonEmpty(result.Username, user.Value<string>("username"), user.Value<string>("nickname"));
        result.DisplayName = FirstNonEmpty(result.DisplayName, user.Value<string>("displayName"), user.Value<string>("name"), user.Value<string>("nickname"));
        result.Handle = FirstNonEmpty(result.Handle, user.Value<string>("handle"), user.Value<string>("username"), user.Value<string>("slug"));
        result.PlayerId = FirstNonEmpty(result.PlayerId, user.Value<string>("playerId"), user["player"]?["id"]?.ToString());
        result.AvatarUrl = NormalizeAvatarUrl(FirstNonEmpty(result.AvatarUrl, user.Value<string>("avatarUrl"), user.Value<string>("profileImageUrl"), user.Value<string>("profileImage"), user.Value<string>("picture"), user.Value<string>("image"), user["avatar"]?["url"]?.ToString(), user["profile"]?["avatarUrl"]?.ToString()));
    }

    private static void EnsureIdentity(TufAuthResult result)
    {
        result.Username = FirstNonEmpty(result.Username, result.Handle, result.DisplayName);
        result.DisplayName = FirstNonEmpty(result.DisplayName, result.Username, result.Handle);
        if (string.IsNullOrWhiteSpace(result.UserId) || string.IsNullOrWhiteSpace(result.DisplayName))
        {
            throw new InvalidOperationException("TUF authorization succeeded, but the public user profile was incomplete.");
        }
    }

    private static string ReadApiErrorMessage(WebException ex)
    {
        var text = string.Empty;
        try
        {
            using var stream = ex.Response?.GetResponseStream();
            if (stream != null)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8);
                text = reader.ReadToEnd();
            }
        }
        catch
        {
        }

        try
        {
            var json = JObject.Parse(text);
            return FirstNonEmpty(json.Value<string>("error_description"), json.Value<string>("message"), json.Value<string>("error"), ex.Message);
        }
        catch
        {
            return string.IsNullOrWhiteSpace(text) ? ex.Message : text;
        }
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }
        return string.Empty;
    }

    private sealed class OAuthMetadata
    {
        public string AuthorizationEndpoint { get; set; } = string.Empty;
        public string TokenEndpoint { get; set; } = string.Empty;
        public string RevocationEndpoint { get; set; } = string.Empty;
        public string UserEndpoint { get; set; } = string.Empty;
    }
}

}
