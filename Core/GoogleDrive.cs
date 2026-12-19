using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scrapbook.Core;

/// <summary>
/// The OAuth client embedded at build time by GoogleClient.targets (generated into obj\, never in the repo).
/// Id and Secret are null in a build without the client file.
/// </summary>
static partial class GoogleClient { }

/// <summary>Why a Google Drive operation failed (the UI shows a message per kind).</summary>
public enum DriveErrorKind
{
    /// <summary>Anything else: unexpected answer, server error, local file problem, sign-in not available.</summary>
    Failed,
    /// <summary>Cancelled by the caller, or the browser sign-in was not finished in time.</summary>
    Cancelled,
    /// <summary>The user refused access in the browser, or unticked the Drive permission.</summary>
    Denied,
    /// <summary>No network, DNS failure, connection dropped, or no answer in time.</summary>
    Offline,
    /// <summary>No stored sign-in, or Google no longer accepts it (revoked or expired): connect again.</summary>
    NotConnected,
}

public sealed class GoogleDriveException : Exception
{
    public DriveErrorKind Kind { get; }
    /// <summary>HTTP status of the answer that caused the error (0 when there was no answer).</summary>
    public int Status { get; }

    public GoogleDriveException(DriveErrorKind kind, string message, Exception inner = null, int status = 0) : base(message, inner)
    {
        Kind = kind;
        Status = status;
    }
}

/// <summary>A backup file in the app's Drive folder. Created is UTC.</summary>
public sealed record DriveFile(string Id, string Name, long Size, DateTime Created);

/// <summary>
/// Google Drive backup client (BCL only).
/// Sign-in: OAuth 2.0 for installed apps — system browser, loopback redirect to http://127.0.0.1:&lt;free port&gt;/, PKCE (S256)
/// and a random state. Scope is only drive.file, so the app sees nothing but the files it created itself.
/// The refresh token is stored DPAPI-protected (current user) in &lt;cache&gt;\google.token; the access token lives in memory only.
/// Backups go to a "Creaps Scrapbook" folder with resumable uploads (8 MiB chunks, resumes after a dropped connection).
/// All failures are thrown as <see cref="GoogleDriveException"/>. Tokens, codes and secrets are never logged.
/// </summary>
public static class GoogleDrive
{
    public const string Scope = "https://www.googleapis.com/auth/drive.file";
    public const string FolderName = "Creaps Scrapbook";
    public const string BackupExtension = ".scrapbook-backup";

    // Endpoints (fields so tests can point them at a local fake).
    public static string AuthUrl = "https://accounts.google.com/o/oauth2/v2/auth";
    public static string TokenUrl = "https://oauth2.googleapis.com/token";
    public static string RevokeUrl = "https://oauth2.googleapis.com/revoke";
    public static string ApiBase = "https://www.googleapis.com";

    /// <summary>Tests: when TestClientId is set, TestClientId/TestClientSecret are used instead of the embedded client.</summary>
    public static string TestClientId, TestClientSecret;

    static string tokenFolder;
    /// <summary>Folder of the stored sign-in (google.token). Defaults to AppPaths.Cache; tests set a temp folder (null = default).</summary>
    public static string TokenFolder { get => tokenFolder ?? AppPaths.Cache; set => tokenFolder = value; }

    /// <summary>How long ConnectAsync waits for the browser sign-in.</summary>
    public static TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Opens the sign-in page. Tests replace it. The returned task does not need to wait for the sign-in.</summary>
    public static Func<string, Task> OpenBrowser = DefaultOpenBrowser;

    const string FolderMime = "application/vnd.google-apps.folder";
    const string FileMime = "application/octet-stream";
    const int ChunkSize = 8 * 1024 * 1024;   // Drive needs every chunk but the last to be a multiple of 256 KiB
    const int MaxUploadRetries = 3;
    static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(60);
    static readonly TimeSpan ChunkTimeout = TimeSpan.FromMinutes(10);
    static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60);
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Creaps.Scrapbook.google");
    static readonly Regex IdPattern = new("^[A-Za-z0-9_-]{1,256}$", RegexOptions.CultureInvariant);

    static readonly HttpClient http = new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(20),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        UseCookies = false,
        AllowAutoRedirect = false,
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    static readonly SemaphoreSlim tokenLock = new(1, 1);
    static readonly SemaphoreSlim folderLock = new(1, 1);
    static string accessToken;
    static DateTime accessExpiry;
    static string folderId;

    static string ClientId => TestClientId ?? GoogleClient.Id;
    static string ClientSecret => TestClientId != null ? TestClientSecret : GoogleClient.Secret;
    static string TokenFile => Path.Combine(TokenFolder, "google.token");
    static string Api => ApiBase.TrimEnd('/');

    /// <summary>True when this build has an OAuth client (otherwise the UI hides Drive backup).</summary>
    public static bool Available => !string.IsNullOrEmpty(ClientId);

    /// <summary>True when a sign-in is stored (it may still turn out to be revoked on the next call).</summary>
    public static bool Connected => File.Exists(TokenFile);

    static Task DefaultOpenBrowser(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>Forgets the in-memory access token and folder id (tests, after changing endpoints or the token folder).</summary>
    internal static void ResetSession()
    {
        accessToken = null;
        accessExpiry = default;
        folderId = null;
    }

    // =============================================================== sign-in

    /// <summary>
    /// Full browser sign-in. Waits up to <see cref="SignInTimeout"/> (or until <paramref name="ct"/>) for the redirect,
    /// exchanges the code and stores the refresh token. Throws GoogleDriveException (Cancelled, Denied, Offline, Failed).
    /// </summary>
    public static Task ConnectAsync(CancellationToken ct) => Guard("connect", async () => { await ConnectCoreAsync(ct).ConfigureAwait(false); return true; }, ct);

    static async Task ConnectCoreAsync(CancellationToken ct)
    {
        if (!Available) throw new GoogleDriveException(DriveErrorKind.Failed, "Google sign-in is not available in this build.");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(64));                          // 86 characters
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Server.ExclusiveAddressUse = true;
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var redirect = $"http://127.0.0.1:{port}/";
            var url = AuthUrl + "?" + Query(
                ("client_id", ClientId),
                ("redirect_uri", redirect),
                ("response_type", "code"),
                ("scope", Scope),
                ("code_challenge", challenge),
                ("code_challenge_method", "S256"),
                ("state", state),
                ("access_type", "offline"),
                ("prompt", "consent"));

            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(SignInTimeout);
            var redirectTask = WaitForRedirectAsync(listener, wait.Token);

            Task browser;
            try { browser = OpenBrowser(url) ?? Task.CompletedTask; }
            catch (Exception e) { browser = Task.FromException(e); }
            var first = await Task.WhenAny(browser, redirectTask).ConfigureAwait(false);
            if (first == browser && browser.IsFaulted)
            {
                wait.Cancel();
                Observe(redirectTask);
                throw new GoogleDriveException(DriveErrorKind.Failed, "The browser could not be opened.", browser.Exception?.GetBaseException());
            }
            Observe(browser);

            LoopbackRequest req;
            try { req = await redirectTask.ConfigureAwait(false); }
            catch (OperationCanceledException e)
            {
                throw new GoogleDriveException(DriveErrorKind.Cancelled, ct.IsCancellationRequested ? "Sign-in was cancelled." : "Sign-in was not finished in time.", e);
            }

            using (req)
            {
                try
                {
                    req.Query.TryGetValue("state", out var gotState);
                    if (gotState == null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(gotState), Encoding.ASCII.GetBytes(state)))
                        throw new GoogleDriveException(DriveErrorKind.Failed, "Sign-in answer did not match the request (state).");
                    if (req.Query.TryGetValue("error", out var error))
                        throw error == "access_denied"
                            ? new GoogleDriveException(DriveErrorKind.Denied, "Access was not granted.")
                            : new GoogleDriveException(DriveErrorKind.Failed, "Sign-in failed (" + ShortCode(error) + ").");
                    if (!req.Query.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
                        throw new GoogleDriveException(DriveErrorKind.Failed, "Sign-in answer had no code.");

                    await ExchangeCodeAsync(code, verifier, redirect, ct).ConfigureAwait(false);
                    await req.RespondAsync(true).ConfigureAwait(false);
                    Store.Log("google: connected");
                }
                catch
                {
                    await req.RespondAsync(false).ConfigureAwait(false);
                    throw;
                }
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    static async Task ExchangeCodeAsync(string code, string verifier, string redirect, CancellationToken ct)
    {
        var (status, json) = await PostFormAsync(TokenUrl, new()
        {
            ["code"] = code,
            ["client_id"] = ClientId,
            ["client_secret"] = ClientSecret ?? "",
            ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirect,
        }, ct).ConfigureAwait(false);
        if (status != 200)
        {
            var err = Str(json, "error");
            Store.Log($"google: code exchange HTTP {status} {ShortCode(err)}");
            throw new GoogleDriveException(DriveErrorKind.Failed, $"Google did not accept the sign-in (HTTP {status}).", status: status);
        }
        var access = Str(json, "access_token");
        var refresh = Str(json, "refresh_token");
        var scope = Str(json, "scope");
        if (scope != null && !scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(Scope))
        {
            // Granular consent: the user unticked the Drive permission. Give back what was granted.
            await RevokeQuietlyAsync(refresh ?? access).ConfigureAwait(false);
            throw new GoogleDriveException(DriveErrorKind.Denied, "Access to Google Drive was not granted.");
        }
        if (string.IsNullOrEmpty(refresh) || string.IsNullOrEmpty(access))
            throw new GoogleDriveException(DriveErrorKind.Failed, "Google did not return a lasting sign-in.");

        await tokenLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            SaveRefreshToken(refresh);
            SetAccessToken(access, json);
            folderId = null;
        }
        finally { tokenLock.Release(); }
    }

    /// <summary>Revokes the stored sign-in at Google (network errors are ignored), deletes it and forgets the session.</summary>
    public static async Task DisconnectAsync()
    {
        string refresh;
        await tokenLock.WaitAsync().ConfigureAwait(false);
        try
        {
            refresh = ReadRefreshToken();
            DeleteTokenFile();
            accessToken = null;
            accessExpiry = default;
            folderId = null;
        }
        finally { tokenLock.Release(); }
        if (refresh != null) await RevokeQuietlyAsync(refresh).ConfigureAwait(false);
        Store.Log("google: disconnected");
    }

    static async Task RevokeQuietlyAsync(string token)
    {
        if (string.IsNullOrEmpty(token)) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var req = new HttpRequestMessage(HttpMethod.Post, RevokeUrl) { Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }) };
            using var res = await http.SendAsync(req, cts.Token).ConfigureAwait(false);
            Store.Log($"google: revoke HTTP {(int)res.StatusCode}");
        }
        catch (Exception e) { Store.Log("google: revoke skipped (" + e.GetType().Name + ")"); }
    }

    // =============================================================== loopback receiver

    /// <summary>The browser's redirect to the loopback address. The connection stays open until RespondAsync, so the page can tell the real outcome.</summary>
    sealed class LoopbackRequest : IDisposable
    {
        readonly TcpClient client;
        readonly NetworkStream stream;
        bool responded;
        public Dictionary<string, string> Query { get; }

        public LoopbackRequest(TcpClient client, NetworkStream stream, Dictionary<string, string> query)
        {
            this.client = client;
            this.stream = stream;
            Query = query;
        }

        public async Task RespondAsync(bool ok)
        {
            if (responded) return;
            responded = true;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await WriteResponseAsync(stream, ok ? 200 : 400, ok ? PageOk : PageFail, cts.Token).ConfigureAwait(false);
                client.Client.Shutdown(SocketShutdown.Send);
            }
            catch { }
        }

        public void Dispose() => client.Dispose();
    }

    const string PageStyle = "body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;font:16px/1.5 'Segoe UI',system-ui,sans-serif;background:#f6f1e7;color:#2b2622}" +
                             "main{max-width:30rem;margin:1rem;padding:2rem 2.5rem;background:#fffdf8;border-radius:14px;box-shadow:0 6px 24px rgba(0,0,0,.08);text-align:center}" +
                             "h1{font-size:1.2rem;margin:0 0 .6rem}p{margin:0;color:#5a524b}";
    /// <summary>The page the browser shows after sign-in, in the app's language (fixed texts from the language files, nothing from the request).</summary>
    static string HtmlPage(string title, string text) =>
        "<!doctype html><html lang=\"" + Loc.Lang + "\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
        "<title>Scrapbook</title><style>" + PageStyle + "</style></head><body><main><h1>" + System.Net.WebUtility.HtmlEncode(title) + "</h1><p>" + System.Net.WebUtility.HtmlEncode(text) + "</p></main></body></html>";
    static string PageOk => HtmlPage(Loc.T("drive.pageOkTitle"), Loc.T("drive.pageClose"));
    static string PageFail => HtmlPage(Loc.T("drive.pageFailTitle"), Loc.T("drive.pageCloseRetry"));

    static async Task WriteResponseAsync(NetworkStream s, int status, string html, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(html ?? "");
        var reason = status switch { 200 => "OK", 400 => "Bad Request", 404 => "Not Found", 405 => "Method Not Allowed", _ => "Error" };
        var head = $"HTTP/1.1 {status} {reason}\r\n" +
                   "Content-Type: text/html; charset=utf-8\r\n" +
                   $"Content-Length: {body.Length}\r\n" +
                   "Cache-Control: no-store\r\n" +
                   "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'\r\n" +
                   "Referrer-Policy: no-referrer\r\n" +
                   "X-Content-Type-Options: nosniff\r\n" +
                   "Connection: close\r\n\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(head), ct).ConfigureAwait(false);
        await s.WriteAsync(body, ct).ConfigureAwait(false);
        await s.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Accepts loopback connections until one is "GET /?code=..|error=..". Connections are handled in parallel, so a
    /// browser's idle pre-connection cannot hold up the real redirect. Other requests (favicon, etc.) get a 404.
    /// </summary>
    static async Task<LoopbackRequest> WaitForRedirectAsync(TcpListener listener, CancellationToken ct)
    {
        var winner = new TaskCompletionSource<LoopbackRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = ct.Register(() => winner.TrySetCanceled(ct));
        _ = AcceptLoop();
        return await winner.Task.ConfigureAwait(false);

        async Task AcceptLoop()
        {
            while (!winner.Task.IsCompleted)
            {
                TcpClient c;
                try { c = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
                catch { return; }                                  // stopped or cancelled
                _ = HandleAsync(c);
            }
        }

        async Task HandleAsync(TcpClient c)
        {
            var keep = false;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(15));
                var s = c.GetStream();
                var line = await ReadRequestLineAsync(s, cts.Token).ConfigureAwait(false);
                var parts = line?.Split(' ');
                if (parts == null || parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return;
                if (parts[0] != "GET") { await WriteResponseAsync(s, 405, "", cts.Token).ConfigureAwait(false); return; }
                var target = parts[1];
                var q = target.IndexOf('?');
                var path = q < 0 ? target : target[..q];
                var query = q < 0 ? new Dictionary<string, string>() : ParseQuery(target[(q + 1)..]);
                if (path != "/" || !(query.ContainsKey("code") || query.ContainsKey("error")))
                {
                    await WriteResponseAsync(s, 404, "", cts.Token).ConfigureAwait(false);
                    return;
                }
                var r = new LoopbackRequest(c, s, query);
                if (winner.TrySetResult(r)) keep = true;
                else await WriteResponseAsync(s, 400, PageFail, cts.Token).ConfigureAwait(false);
            }
            catch { }
            finally { if (!keep) c.Dispose(); }
        }
    }

    /// <summary>Reads the request head (up to 16 KiB, until the blank line) and returns its first line.</summary>
    static async Task<string> ReadRequestLineAsync(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[16 * 1024];
        var n = 0;
        while (n < buf.Length)
        {
            var r = await s.ReadAsync(buf.AsMemory(n), ct).ConfigureAwait(false);
            if (r == 0) break;
            n += r;
            if (buf.AsSpan(0, n).IndexOf("\r\n\r\n"u8) >= 0) break;
        }
        var head = Encoding.ASCII.GetString(buf, 0, n);
        var end = head.IndexOf("\r\n", StringComparison.Ordinal);
        return end < 0 ? null : head[..end];
    }

    static Dictionary<string, string> ParseQuery(string qs)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in qs.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = pair.IndexOf('=');
            var k = Unescape(i < 0 ? pair : pair[..i]);
            var v = i < 0 ? "" : Unescape(pair[(i + 1)..]);
            d.TryAdd(k, v);                                         // first value wins
        }
        return d;
        static string Unescape(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
    }

    // =============================================================== tokens

    static string ReadRefreshToken()
    {
        var f = TokenFile;
        if (!File.Exists(f)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(f), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            Store.Log("google: stored sign-in could not be read; removed");
            DeleteTokenFile();
            return null;
        }
    }

    static void SaveRefreshToken(string refresh)
    {
        var f = TokenFile;
        Directory.CreateDirectory(Path.GetDirectoryName(f));
        var tmp = f + ".tmp";
        File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(refresh), Entropy, DataProtectionScope.CurrentUser));
        File.Move(tmp, f, true);
    }

    static void DeleteTokenFile()
    {
        try { File.Delete(TokenFile); } catch (Exception e) { Store.Log("google: token file not deleted (" + e.GetType().Name + ")"); }
        try { File.Delete(TokenFile + ".tmp"); } catch { }
    }

    static void SetAccessToken(string token, JsonElement json)
    {
        var seconds = json.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
        var margin = seconds > 120 ? 60 : seconds / 2;
        accessToken = token;
        accessExpiry = DateTime.UtcNow.AddSeconds(seconds - margin);
    }

    /// <summary>A valid access token, refreshed when it is about to expire or when <paramref name="rejected"/> (the token a 401 came back for) is still the current one.</summary>
    static async Task<string> GetAccessTokenAsync(string rejected, CancellationToken ct)
    {
        await tokenLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (accessToken != null && accessToken != rejected && DateTime.UtcNow < accessExpiry) return accessToken;
            accessToken = null;
            var refresh = ReadRefreshToken() ?? throw new GoogleDriveException(DriveErrorKind.NotConnected, "Not connected to Google Drive.");
            var (status, json) = await PostFormAsync(TokenUrl, new()
            {
                ["client_id"] = ClientId,
                ["client_secret"] = ClientSecret ?? "",
                ["refresh_token"] = refresh,
                ["grant_type"] = "refresh_token",
            }, ct).ConfigureAwait(false);
            var access = status == 200 ? Str(json, "access_token") : null;
            if (!string.IsNullOrEmpty(access))
            {
                SetAccessToken(access, json);
                return access;
            }
            var err = Str(json, "error");
            Store.Log($"google: token refresh HTTP {status} {ShortCode(err)}");
            if (err == "invalid_grant")
            {
                // Revoked by the user, expired, or the password changed: the stored sign-in is useless now.
                DeleteTokenFile();
                folderId = null;
                throw new GoogleDriveException(DriveErrorKind.NotConnected, "Google no longer accepts the sign-in; connect again.", status: status);
            }
            throw new GoogleDriveException(DriveErrorKind.Failed, $"Google token refresh failed (HTTP {status}).", status: status);
        }
        finally { tokenLock.Release(); }
    }

    /// <summary>POSTs a form (no Authorization header) and returns the status and parsed JSON body (default when not JSON).</summary>
    static async Task<(int status, JsonElement json)> PostFormAsync(string url, Dictionary<string, string> form, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        using var res = await SendRawAsync(req, ct, CallTimeout, HttpCompletionOption.ResponseContentRead).ConfigureAwait(false);
        var text = await ReadTextAsync(res, ct).ConfigureAwait(false);
        return ((int)res.StatusCode, ParseJson(text));
    }

    // =============================================================== HTTP

    /// <summary>Sends without authentication; network problems and timeouts become Offline, caller cancellation becomes Cancelled.</summary>
    static async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage req, CancellationToken ct, TimeSpan timeout, HttpCompletionOption completion)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { return await http.SendAsync(req, completion, cts.Token).ConfigureAwait(false); }
        catch (Exception e) { throw MapNet(e, ct); }
    }

    /// <summary>Sends a Drive API request with the access token; on 401 refreshes once and sends a fresh request again.</summary>
    static async Task<HttpResponseMessage> ApiAsync(Func<HttpRequestMessage> make, CancellationToken ct, TimeSpan timeout, HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        string used = null;
        for (var attempt = 0; ; attempt++)
        {
            used = await GetAccessTokenAsync(used, ct).ConfigureAwait(false);
            using var req = make();
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", used);
            var res = await SendRawAsync(req, ct, timeout, completion).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                res.Dispose();
                Store.Log("google: HTTP 401, refreshing the access token");
                continue;
            }
            return res;
        }
    }

    static async Task<JsonElement> GetJsonAsync(string op, string url, CancellationToken ct)
    {
        using var res = await ApiAsync(() => new HttpRequestMessage(HttpMethod.Get, url), ct, CallTimeout).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode) throw await HttpErrorAsync(op, res, ct).ConfigureAwait(false);
        return ParseJson(await ReadTextAsync(res, ct).ConfigureAwait(false));
    }

    static async Task<string> ReadTextAsync(HttpResponseMessage res, CancellationToken ct)
    {
        try { return await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false); }
        catch (Exception e) { throw MapNet(e, ct); }
    }

    static async Task<GoogleDriveException> HttpErrorAsync(string op, HttpResponseMessage res, CancellationToken ct)
    {
        var status = (int)res.StatusCode;
        string reason = null;
        try
        {
            var json = ParseJson(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            {
                if (err.TryGetProperty("errors", out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0)
                    reason = Str(list[0], "reason");
                reason ??= Str(err, "status");
            }
        }
        catch { }
        Store.Log($"google: {op} HTTP {status} {ShortCode(reason)}");
        var msg = $"Google Drive refused the request ({op}, HTTP {status}{(reason != null ? ", " + ShortCode(reason) : "")}).";
        return new GoogleDriveException(DriveErrorKind.Failed, msg, status: status);
    }

    static GoogleDriveException MapNet(Exception e, CancellationToken ct) => e switch
    {
        GoogleDriveException g => g,
        OperationCanceledException when ct.IsCancellationRequested => new GoogleDriveException(DriveErrorKind.Cancelled, "Cancelled.", e),
        OperationCanceledException or TimeoutException => new GoogleDriveException(DriveErrorKind.Offline, "Google did not answer in time.", e),
        HttpRequestException { HttpRequestError: HttpRequestError.InvalidResponse } => new GoogleDriveException(DriveErrorKind.Failed, "Google sent an invalid answer.", e),
        HttpRequestException or IOException or SocketException => new GoogleDriveException(DriveErrorKind.Offline, "Google could not be reached.", e),
        _ => new GoogleDriveException(DriveErrorKind.Failed, e.Message, e),
    };

    /// <summary>Runs a public operation: every failure leaves as a GoogleDriveException and is logged (kind and short message only).</summary>
    static async Task<T> Guard<T>(string op, Func<Task<T>> body, CancellationToken ct)
    {
        try { return await body().ConfigureAwait(false); }
        catch (Exception e)
        {
            var g = e switch
            {
                GoogleDriveException x => x,
                OperationCanceledException when ct.IsCancellationRequested => new GoogleDriveException(DriveErrorKind.Cancelled, "Cancelled.", e),
                _ => new GoogleDriveException(DriveErrorKind.Failed, e.Message, e),
            };
            Store.Log($"google: {op} failed: {g.Kind} - {g.Message}");
            throw g;
        }
    }

    // =============================================================== folder

    static async Task<string> GetFolderIdAsync(bool create, CancellationToken ct)
    {
        var cached = folderId;
        if (cached != null) return cached;
        await folderLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (folderId != null) return folderId;
            var q = $"name='{FolderName}' and mimeType='{FolderMime}' and trashed=false";
            var url = $"{Api}/drive/v3/files?q={Esc(q)}&spaces=drive&orderBy=createdTime&pageSize=10&fields={Esc("files(id)")}";
            var json = await GetJsonAsync("find folder", url, ct).ConfigureAwait(false);
            string id = null;
            if (json.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array && files.GetArrayLength() > 0)
                id = Str(files[0], "id");
            if (id == null)
            {
                if (!create) return null;
                var body = JsonSerializer.Serialize(new Dictionary<string, string> { ["name"] = FolderName, ["mimeType"] = FolderMime });
                using var res = await ApiAsync(() => new HttpRequestMessage(HttpMethod.Post, $"{Api}/drive/v3/files?fields=id") { Content = JsonBody(body) }, ct, CallTimeout).ConfigureAwait(false);
                if (!res.IsSuccessStatusCode) throw await HttpErrorAsync("create folder", res, ct).ConfigureAwait(false);
                id = Str(ParseJson(await ReadTextAsync(res, ct).ConfigureAwait(false)), "id");
                Store.Log("google: folder created");
            }
            folderId = ValidId(id);
            return folderId;
        }
        finally { folderLock.Release(); }
    }

    static void ForgetFolder(string id) => Interlocked.CompareExchange(ref folderId, null, id);

    // =============================================================== upload

    /// <summary>
    /// Uploads <paramref name="file"/> as <paramref name="name"/> into the app's Drive folder with a resumable upload and returns
    /// the Drive file id. Progress is reported as 0..1. A dropped connection is resumed (up to 3 retries in a row); the result is
    /// checked against the local file (size and MD5).
    /// </summary>
    public static Task<string> UploadAsync(string file, string name, IProgress<double> progress, CancellationToken ct) =>
        Guard("upload", () => UploadCoreAsync(file, name, progress, ct), ct);

    static async Task<string> UploadCoreAsync(string file, string name, IProgress<double> progress, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        ArgumentException.ThrowIfNullOrEmpty(name);
        await using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
        var total = fs.Length;
        var session = await StartUploadAsync(name, total, ct).ConfigureAwait(false);

        progress?.Report(0);
        var buffer = new byte[(int)Math.Clamp(total, 1, ChunkSize)];
        long pos = 0;
        var failures = 0;
        var needStatus = total == 0;          // an empty file is finished with a status request
        JsonElement result;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            HttpResponseMessage res;
            var sentFrom = pos;
            try
            {
                if (needStatus)
                {
                    res = await ApiAsync(() => UploadRequest(session, null, 0, 0, total), ct, CallTimeout).ConfigureAwait(false);
                }
                else
                {
                    var len = (int)Math.Min(ChunkSize, total - pos);
                    fs.Position = pos;
                    await fs.ReadExactlyAsync(buffer.AsMemory(0, len), ct).ConfigureAwait(false);
                    var from = pos;
                    res = await ApiAsync(() => UploadRequest(session, buffer, from, len, total), ct, ChunkTimeout).ConfigureAwait(false);
                }
            }
            catch (GoogleDriveException e) when (e.Kind == DriveErrorKind.Offline && failures < MaxUploadRetries)
            {
                failures++;
                Store.Log($"google: upload interrupted, retry {failures}/{MaxUploadRetries}");
                await Task.Delay(RetryDelay(failures), ct).ConfigureAwait(false);
                needStatus = true;
                continue;
            }

            using (res)
            {
                var code = (int)res.StatusCode;
                if (code is 200 or 201)
                {
                    result = ParseJson(await ReadTextAsync(res, ct).ConfigureAwait(false));
                    break;
                }
                if (code == 308)
                {
                    var next = UploadedUpTo(res);
                    if (next < 0 || next > total) throw new GoogleDriveException(DriveErrorKind.Failed, "Google Drive sent an invalid upload range.", status: code);
                    var stalled = !needStatus && next <= sentFrom;
                    pos = next;
                    needStatus = false;
                    progress?.Report(total == 0 ? 1 : (double)pos / total);
                    if (!stalled) { failures = 0; continue; }
                    if (++failures > MaxUploadRetries) throw new GoogleDriveException(DriveErrorKind.Failed, "The upload is not making progress.", status: code);
                    await Task.Delay(RetryDelay(failures), ct).ConfigureAwait(false);
                    continue;
                }
                if (code is 408 or 429 or 500 or 502 or 503 or 504 && failures < MaxUploadRetries)
                {
                    failures++;
                    Store.Log($"google: upload HTTP {code}, retry {failures}/{MaxUploadRetries}");
                    await Task.Delay(RetryDelay(failures), ct).ConfigureAwait(false);
                    needStatus = true;
                    continue;
                }
                if (code is 404 or 410) throw new GoogleDriveException(DriveErrorKind.Failed, "The upload session expired; try again.", status: code);
                throw await HttpErrorAsync("upload", res, ct).ConfigureAwait(false);
            }
        }

        var id = ValidId(Str(result, "id"));
        if (long.TryParse(Str(result, "size"), NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size != total)
        {
            await DeleteQuietlyAsync(id).ConfigureAwait(false);
            throw new GoogleDriveException(DriveErrorKind.Failed, "The uploaded file does not match the local file (size).");
        }
        var md5 = Str(result, "md5Checksum");
        if (md5 != null)
        {
            fs.Position = 0;
            var local = Convert.ToHexStringLower(await MD5.HashDataAsync(fs, ct).ConfigureAwait(false));
            if (!string.Equals(local, md5, StringComparison.OrdinalIgnoreCase))
            {
                await DeleteQuietlyAsync(id).ConfigureAwait(false);
                throw new GoogleDriveException(DriveErrorKind.Failed, "The uploaded file does not match the local file (checksum).");
            }
        }
        progress?.Report(1);
        Store.Log($"google: uploaded {total} bytes");
        return id;
    }

    /// <summary>Starts a resumable upload session and returns its address (checked to be on the API host).</summary>
    static async Task<Uri> StartUploadAsync(string name, long total, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var folder = await GetFolderIdAsync(true, ct).ConfigureAwait(false);
            var meta = JsonSerializer.Serialize(new { name, parents = new[] { folder }, mimeType = FileMime });
            using var res = await ApiAsync(() =>
            {
                var m = new HttpRequestMessage(HttpMethod.Post, $"{Api}/upload/drive/v3/files?uploadType=resumable&fields={Esc("id,name,size,md5Checksum")}") { Content = JsonBody(meta) };
                m.Headers.TryAddWithoutValidation("X-Upload-Content-Type", FileMime);
                m.Headers.TryAddWithoutValidation("X-Upload-Content-Length", total.ToString(CultureInfo.InvariantCulture));
                return m;
            }, ct, CallTimeout).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.NotFound && attempt == 0)
            {
                ForgetFolder(folder);                              // the folder was deleted meanwhile: find or create it again
                continue;
            }
            if (!res.IsSuccessStatusCode) throw await HttpErrorAsync("start upload", res, ct).ConfigureAwait(false);
            var loc = res.Headers.Location ?? throw new GoogleDriveException(DriveErrorKind.Failed, "Google Drive did not return an upload address.");
            var api = new Uri(Api);
            if (!loc.IsAbsoluteUri) loc = new Uri(api, loc);
            // The access token is sent to this address too: only accept the API host itself.
            if (loc.Scheme != api.Scheme || !string.Equals(loc.Host, api.Host, StringComparison.OrdinalIgnoreCase) || loc.Port != api.Port)
                throw new GoogleDriveException(DriveErrorKind.Failed, "Google Drive returned an unexpected upload address.");
            return loc;
        }
    }

    /// <summary>A chunk PUT (Content-Range: bytes a-b/total), or a status request (Content-Range: bytes */total) when data is null.</summary>
    static HttpRequestMessage UploadRequest(Uri session, byte[] data, long from, int len, long total)
    {
        var content = data == null ? new ByteArrayContent(Array.Empty<byte>()) : new ByteArrayContent(data, 0, len);
        content.Headers.ContentRange = data == null || len == 0 ? new ContentRangeHeaderValue(total) : new ContentRangeHeaderValue(from, from + len - 1, total);
        content.Headers.ContentType = new MediaTypeHeaderValue(FileMime);
        return new HttpRequestMessage(HttpMethod.Put, session) { Content = content };
    }

    /// <summary>Bytes Google has stored, from the 308 answer's "Range: bytes=0-N" header (0 when absent; -1 when malformed).</summary>
    static long UploadedUpTo(HttpResponseMessage res)
    {
        string value = null;
        if (res.Headers.NonValidated.TryGetValues("Range", out var values)) value = values.ToString();
        if (string.IsNullOrEmpty(value)) return 0;
        var m = Regex.Match(value, @"^\s*bytes=0-(\d+)\s*$", RegexOptions.CultureInvariant);
        return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var last) ? last + 1 : -1;
    }

    static TimeSpan RetryDelay(int failures) => TimeSpan.FromMilliseconds(500 * (1 << Math.Min(failures - 1, 4)) + Random.Shared.Next(250));

    // =============================================================== list / download / delete

    /// <summary>Backups (*.scrapbook-backup) in the app's Drive folder, newest first. Empty when the folder does not exist yet.</summary>
    public static Task<List<DriveFile>> ListBackupsAsync(CancellationToken ct) => Guard("list", () => ListCoreAsync(ct), ct);

    /// <summary>The signed-in account's e-mail (Drive "about", allowed with the drive.file scope), shown in the app only.</summary>
    public static Task<string> GetAccountEmailAsync(CancellationToken ct) => Guard("about", async () =>
    {
        var j = await GetJsonAsync("about", $"{Api}/drive/v3/about?fields={Esc("user(emailAddress)")}", ct).ConfigureAwait(false);
        return j.TryGetProperty("user", out var u) && u.TryGetProperty("emailAddress", out var e) ? e.GetString() : null;
    }, ct);

    static async Task<List<DriveFile>> ListCoreAsync(CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var folder = await GetFolderIdAsync(false, ct).ConfigureAwait(false);
            var list = new List<DriveFile>();
            if (folder == null) return list;
            try
            {
                string page = null;
                var pages = 0;
                do
                {
                    var url = $"{Api}/drive/v3/files?q={Esc($"'{folder}' in parents and trashed=false")}&spaces=drive&orderBy={Esc("createdTime desc")}" +
                              $"&pageSize=100&fields={Esc("nextPageToken,files(id,name,size,createdTime)")}" + (page != null ? "&pageToken=" + Esc(page) : "");
                    var json = await GetJsonAsync("list", url, ct).ConfigureAwait(false);
                    if (json.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
                        foreach (var f in files.EnumerateArray())
                        {
                            var id = Str(f, "id");
                            var name = Str(f, "name");
                            if (id == null || !IdPattern.IsMatch(id) || name == null || !name.EndsWith(BackupExtension, StringComparison.OrdinalIgnoreCase)) continue;
                            long.TryParse(Str(f, "size"), NumberStyles.None, CultureInfo.InvariantCulture, out var size);
                            DateTime.TryParse(Str(f, "createdTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var created);
                            list.Add(new DriveFile(id, name, size, created));
                        }
                    page = Str(json, "nextPageToken");
                } while (page != null && ++pages < 100);
                return list.OrderByDescending(f => f.Created).ToList();
            }
            catch (GoogleDriveException e) when (e.Status == 404 && attempt == 0)
            {
                ForgetFolder(folder);
            }
        }
    }

    /// <summary>Downloads a backup to <paramref name="dest"/> (via dest + ".part", checked by size and MD5, then moved into place). Progress 0..1.</summary>
    public static Task DownloadAsync(string id, string dest, IProgress<double> progress, CancellationToken ct) =>
        Guard("download", async () => { await DownloadCoreAsync(id, dest, progress, ct).ConfigureAwait(false); return true; }, ct);

    static async Task DownloadCoreAsync(string id, string dest, IProgress<double> progress, CancellationToken ct)
    {
        ValidId(id);
        ArgumentException.ThrowIfNullOrEmpty(dest);
        var meta = await GetJsonAsync("file info", $"{Api}/drive/v3/files/{id}?fields={Esc("id,size,md5Checksum")}", ct).ConfigureAwait(false);
        var size = long.TryParse(Str(meta, "size"), NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : -1;
        var md5 = Str(meta, "md5Checksum");

        var full = Path.GetFullPath(dest);
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        var part = full + ".part";
        try
        {
            using var res = await ApiAsync(() => new HttpRequestMessage(HttpMethod.Get, $"{Api}/drive/v3/files/{id}?alt=media"), ct, CallTimeout, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) throw await HttpErrorAsync("download", res, ct).ConfigureAwait(false);
            var total = size >= 0 ? size : res.Content.Headers.ContentLength ?? -1;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            long got = 0;
            Stream src;
            try { src = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false); }
            catch (Exception e) { throw MapNet(e, ct); }
            await using (src)
            await using (var outp = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous))
            {
                var buf = new byte[256 * 1024];
                while (true)
                {
                    int n;
                    using (var idle = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        idle.CancelAfter(IdleTimeout);
                        try { n = await src.ReadAsync(buf, idle.Token).ConfigureAwait(false); }
                        catch (Exception e) { throw MapNet(e, ct); }
                    }
                    if (n == 0) break;
                    await outp.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    hash.AppendData(buf, 0, n);
                    got += n;
                    if (total > 0) progress?.Report(Math.Min(1, (double)got / total));
                }
                await outp.FlushAsync(ct).ConfigureAwait(false);
            }
            if (size >= 0 && got != size) throw new GoogleDriveException(DriveErrorKind.Offline, "The download was incomplete.");
            if (md5 != null && !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), md5, StringComparison.OrdinalIgnoreCase))
                throw new GoogleDriveException(DriveErrorKind.Failed, "The downloaded file is damaged (checksum).");
            File.Move(part, full, true);
            progress?.Report(1);
            Store.Log($"google: downloaded {got} bytes");
        }
        catch
        {
            try { File.Delete(part); } catch { }
            throw;
        }
    }

    /// <summary>Deletes a file from Drive (a file that is already gone counts as deleted).</summary>
    public static Task DeleteAsync(string id, CancellationToken ct = default) =>
        Guard("delete", async () => { await DeleteCoreAsync(id, ct).ConfigureAwait(false); return true; }, ct);

    static async Task DeleteCoreAsync(string id, CancellationToken ct)
    {
        ValidId(id);
        using var res = await ApiAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"{Api}/drive/v3/files/{id}"), ct, CallTimeout).ConfigureAwait(false);
        if (res.IsSuccessStatusCode || res.StatusCode == HttpStatusCode.NotFound) return;
        throw await HttpErrorAsync("delete", res, ct).ConfigureAwait(false);
    }

    static async Task DeleteQuietlyAsync(string id)
    {
        try { await DeleteCoreAsync(id, CancellationToken.None).ConfigureAwait(false); } catch { }
    }

    /// <summary>Keeps the newest <paramref name="keep"/> backups (at least 1) and deletes the older ones. Returns how many were deleted.</summary>
    public static Task<int> PruneAsync(int keep = 10, CancellationToken ct = default) => Guard("prune", async () =>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(keep, 1);
        var list = await ListCoreAsync(ct).ConfigureAwait(false);
        var n = 0;
        foreach (var f in list.Skip(keep))
        {
            await DeleteCoreAsync(f.Id, ct).ConfigureAwait(false);
            n++;
        }
        if (n > 0) Store.Log($"google: pruned {n} old backup(s)");
        return n;
    }, ct);

    // =============================================================== helpers

    static string Base64Url(byte[] data) => System.Buffers.Text.Base64Url.EncodeToString(data);

    static string Esc(string s) => Uri.EscapeDataString(s);

    static string Query(params (string k, string v)[] pairs) => string.Join("&", pairs.Select(p => Esc(p.k) + "=" + Esc(p.v)));

    static StringContent JsonBody(string json) => new(json, new UTF8Encoding(false), "application/json");

    static JsonElement ParseJson(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return default;
        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
        catch (JsonException) { return default; }
    }

    static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static string ValidId(string id) =>
        id != null && IdPattern.IsMatch(id) ? id : throw new GoogleDriveException(DriveErrorKind.Failed, "Google Drive returned an unexpected file id.");

    /// <summary>Error codes from Google (e.g. invalid_grant) are safe to log; anything odd is cut and stripped.</summary>
    static string ShortCode(string s) => string.IsNullOrEmpty(s) ? "" : new string(s.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.').Take(40).ToArray());

    static void Observe(Task t) => t.ContinueWith(x => _ = x.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
}
