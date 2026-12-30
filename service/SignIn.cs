using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

// Optional HTTPS companion to the mod. This imports a display name only.
// A nickname is not proof of identity for a room, role or permission.
internal static class SignIn
{
    static string Env(string key) => Environment.GetEnvironmentVariable("ORPHANS_" + key)?.Trim() ?? "";
    static readonly string clientId = Env("EPIC_CLIENT_ID"), clientSecret = Env("EPIC_CLIENT_SECRET"),
        deploymentId = Env("EPIC_DEPLOYMENT_ID"), gameId = Env("GAMEJOLT_GAME_ID"), privateKey = Env("GAMEJOLT_PRIVATE_KEY");
    static readonly HttpClient provider = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 65536
    };
    static readonly Dictionary<string, Attempt> attempts = new(StringComparer.Ordinal);
    const int MaxAttempts = 64, MaxAttemptsPerIp = 8;
    static readonly AttemptThrottle startThrottle = new(MaxAttemptsPerIp, TimeSpan.FromMinutes(1));
    const string Cookie = "__Host-OrphansSession";
    static string origin = "";
    static string Callback => origin + "/accounts/epic";
    static string RandomId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    static bool Identifier(string? s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigitUpper);

    sealed class Attempt(bool epic, bool tr, string ip)
    {
        internal readonly bool Epic = epic;
        internal readonly bool Turkish = tr;
        internal readonly string Ip = ip;
        internal string Id = RandomId(), State = "", Browser = "";
        internal readonly DateTimeOffset Expires = DateTimeOffset.UtcNow.AddMinutes(3);
        internal bool Complete;
        internal string? Name;
        internal string Tr(string en, string tr) => Turkish ? tr : en;
    }

    public static void Map(WebApplication app)
    {
        var address = Env("ACCOUNTS_ORIGIN");
        if (address.Length == 0) return;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.UserInfo != "" || uri.AbsolutePath != "/" || uri.Query != "" || uri.Fragment != "")
            throw new InvalidOperationException("ORPHANS_ACCOUNTS_ORIGIN requires an HTTPS origin.");
        origin = uri.GetLeftPart(UriPartial.Authority);
        _ = Reap(app.Lifetime.ApplicationStopping);
        app.Use(async (ctx, next) =>
        {
            if (!ctx.Request.Path.StartsWithSegments("/accounts")) { await next(ctx); return; }
            if (!ctx.Request.IsHttps || !string.Equals(ctx.Request.Host.Value, uri.Authority, StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            var headers = ctx.Response.Headers;
            headers.CacheControl = "no-store";
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            try { await next(ctx); }
            catch (Exception) { if (!ctx.Response.HasStarted) ctx.Response.StatusCode = 400; }
        });
        app.MapPost("/accounts/start", Start);
        app.MapGet("/accounts/browser/{id}", Browser);
        app.MapGet("/accounts/epic", Epic);
        app.MapPost("/accounts/gamejolt", GameJolt);
        app.MapPost("/accounts/result", Result);
    }

    static async Task Reap(CancellationToken stop)
    {
        using var clock = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await clock.WaitForNextTickAsync(stop))
            {
                var now = DateTimeOffset.UtcNow;
                startThrottle.Prune(now);
                lock (attempts) RemoveExpiredLocked(now);
            }
        }
        catch (OperationCanceledException) { }
    }

    static void RemoveExpiredLocked(DateTimeOffset now)
    {
        foreach (var pair in attempts.Where(pair => pair.Value.Expires <= now).ToArray())
            attempts.Remove(pair.Key);
    }

    static bool Form(HttpContext ctx) =>
        string.Equals(ctx.Request.ContentType?.Split(';')[0], "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase);

    static async Task Start(HttpContext ctx)
    {
        ctx.Response.StatusCode = 400;
        if (!Form(ctx) || ctx.Request.Headers["X-Orphans-Client"] != "1") return;
        var data = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
        string challenge = data["challenge"].ToString(), source = data["provider"].ToString();
        if (!Identifier(challenge) || source is not ("Epic" or "GameJolt")) return;
        bool epic = source == "Epic";
        if (epic ? clientId == "" || clientSecret == "" || deploymentId == "" :
            privateKey == "" || !ulong.TryParse(gameId, out _) || !gameId.All(char.IsAsciiDigit))
        {
            ctx.Response.StatusCode = 503;
            return;
        }

        string ip = ctx.Connection.RemoteIpAddress is { } remote ? RelayServer.SourceKey(remote) : "unknown";
        var now = DateTimeOffset.UtcNow;
        if (!startThrottle.TryAcquire(ip, now)) { ctx.Response.StatusCode = 429; return; }
        var attempt = new Attempt(epic, data["lang"] == "tr", ip);
        lock (attempts)
        {
            RemoveExpiredLocked(now);
            if (attempts.Count >= MaxAttempts || attempts.Values.Count(a => a.Ip == ip) >= MaxAttemptsPerIp ||
                !attempts.TryAdd(challenge, attempt)) { ctx.Response.StatusCode = 429; return; }
        }
        ctx.Response.StatusCode = 200;
        await ctx.Response.WriteAsync(attempt.Id);
    }

    static async Task Browser(HttpContext ctx)
    {
        string? id = ctx.Request.RouteValues["id"] as string;
        if (!Identifier(id)) { ctx.Response.StatusCode = 400; return; }
        Attempt? attempt;
        lock (attempts)
        {
            attempt = attempts.Values.FirstOrDefault(a => a.Id == id);
            if (attempt == null || attempt.Expires <= DateTimeOffset.UtcNow) { ctx.Response.StatusCode = 410; return; }
            attempt.Id = "";
            attempt.State = RandomId();
            attempt.Browser = RandomId();
        }
        ctx.Response.Cookies.Append(Cookie, attempt.Browser, new CookieOptions
        {
            Secure = true, HttpOnly = true, SameSite = SameSiteMode.Lax, Path = "/", Expires = attempt.Expires
        });
        string intro = attempt.Tr("Continue only if you started this sign-in in Orphans. Your display name will appear in the lobby.",
            "Yalnızca bu işlemi Orphans içinde sen başlattıysan devam et. Görünen adın lobide paylaşılacak.");
        string content;
        if (attempt.Epic)
        {
            var url = "https://www.epicgames.com/id/authorize?response_type=code&scope=basic_profile&client_id=" +
                Uri.EscapeDataString(clientId) + "&redirect_uri=" + Uri.EscapeDataString(Callback) + "&state=" + attempt.State;
            content = $"<a href='{HtmlEncoder.Default.Encode(url)}'>" +
                attempt.Tr("Continue with Epic Games", "Epic Games ile devam et") + "</a>";
        }
        else
        {
            content = $"""
                <p>{attempt.Tr("Use a Game Jolt game token. Never enter your password. This service receives the token to verify it with Game Jolt.",
                    "Game Jolt oyun jetonunu kullan. Parolanı asla girme. Bu hizmet jetonu Game Jolt ile doğrulamak için alır.")}</p>
                <form action="/accounts/gamejolt" method="post" autocomplete="off">
                  <input type="hidden" name="state" value="{attempt.State}">
                  <label>{attempt.Tr("Game Jolt username", "Game Jolt kullanıcı adı")}
                    <input name="username" maxlength="64" required autocomplete="off" autocapitalize="none" spellcheck="false">
                  </label>
                  <label>{attempt.Tr("Game token", "Oyun jetonu")}
                    <input type="password" name="token" maxlength="128" required autocomplete="off">
                  </label>
                  <button>{attempt.Tr("Verify game token", "Oyun jetonunu doğrula")}</button>
                </form>
                """;
        }
        await Page(ctx, attempt, "<p>" + intro + "</p>" + content);
    }

    static Attempt? Consume(HttpContext ctx, bool epic, string state)
    {
        var browser = ctx.Request.Cookies[Cookie];
        if (!Identifier(browser) || !Identifier(state)) return null;
        lock (attempts)
        {
            var a = attempts.Values.FirstOrDefault(a => a.Browser == browser && a.State == state && a.Epic == epic);
            if (a == null || a.Expires <= DateTimeOffset.UtcNow || a.Complete) return null;
            // Replay protection includes concurrent callback requests.
            a.State = a.Browser = "";
            return a;
        }
    }

    static async Task Epic(HttpContext ctx)
    {
        var a = Consume(ctx, true, ctx.Request.Query["state"].ToString());
        if (a == null) { ctx.Response.StatusCode = 400; return; }
        string? name = null;
        try
        {
            string code = ctx.Request.Query["code"].ToString();
            if (code.Length is >= 1 and <= 2048 && ctx.Request.Query["code"].Count == 1)
                name = await EpicName(code, ctx.RequestAborted);
        }
        catch (Exception) { }
        await Finish(ctx, a, name);
    }

    static async Task<string?> EpicName(string code, CancellationToken ct)
    {
        using var exchange = new HttpRequestMessage(HttpMethod.Post, "https://api.epicgames.dev/epic/oauth/v2/token");
        exchange.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(clientId + ":" + clientSecret)));
        exchange.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["deployment_id"] = deploymentId, ["code"] = code,
            ["scope"] = "basic_profile", ["redirect_uri"] = Callback
        });
        using var token = await Json(exchange, ct);
        string? id = token.RootElement.GetProperty("account_id").GetString();
        string? access = token.RootElement.GetProperty("access_token").GetString();
        if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(id)) return null;
        using var info = new HttpRequestMessage(HttpMethod.Get,
            "https://api.epicgames.dev/epic/id/v2/accounts?accountId=" + Uri.EscapeDataString(id));
        info.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var accounts = await Json(info, ct);
        foreach (var item in accounts.RootElement.EnumerateArray())
            if (item.GetProperty("accountId").GetString() == id) return item.GetProperty("displayName").GetString();
        return null;
    }

    static async Task GameJolt(HttpContext ctx)
    {
        if (!Form(ctx) || ctx.Request.Headers.Origin != origin) { ctx.Response.StatusCode = 400; return; }
        var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
        var a = Consume(ctx, false, form["state"].ToString());
        if (a == null) { ctx.Response.StatusCode = 400; return; }
        string? name = null;
        try
        {
            string user = form["username"].ToString(), token = form["token"].ToString();
            if (form["username"].Count == 1 && form["token"].Count == 1 && user.Length is >= 1 and <= 64 &&
                token.Length is >= 1 and <= 128 && user.All(c => char.IsAsciiLetterOrDigit(c) || "._-".Contains(c)) &&
                token.All(c => c is >= '!' and <= '~') && await CheckGameJolt(user, token, ctx.RequestAborted))
                name = user;
        }
        catch (Exception) { }
        await Finish(ctx, a, name);
    }

    static async Task<bool> CheckGameJolt(string user, string token, CancellationToken ct)
    {
        string url = "https://api.gamejolt.com/api/game/v1_2/users/auth/?game_id=" + gameId;
        // Game API v1_2 requires SHA-1 or MD5 over the URL, sorted unencoded
        // POST fields and game private key. The token is never a query parameter.
        string input = url + "user_token" + token + "username" + user + privateKey;
        string signature = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(input)));
        using var request = new HttpRequestMessage(HttpMethod.Post, url + "&signature=" + signature);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["user_token"] = token, ["username"] = user
        });
        using var response = await Json(request, ct);
        var success = response.RootElement.GetProperty("response").GetProperty("success");
        return success.ValueKind == JsonValueKind.True || success.ValueKind == JsonValueKind.String && success.GetString() == "true";
    }

    static async Task<JsonDocument> Json(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await provider.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
    }

    static async Task Finish(HttpContext ctx, Attempt a, string? name)
    {
        ctx.Response.Cookies.Delete(Cookie, new CookieOptions { Secure = true, HttpOnly = true, Path = "/" });
        lock (attempts)
        {
            if (a.Expires <= DateTimeOffset.UtcNow || string.IsNullOrWhiteSpace(name) || name.Length > 128) name = null;
            a.Name = name;
            a.Complete = true;
        }
        string message = name == null ? a.Tr("Sign-in failed. Please return to Orphans and try again.",
            "Giriş başarısız. Orphans'a dönüp yeniden dene.") : a.Tr("Signed in. You may close this tab and return to Orphans.",
            "Giriş tamamlandı. Bu sekmeyi kapatıp Orphans'a dönebilirsin.");
        await Page(ctx, a, "<p>" + message + "</p>");
    }

    static async Task Result(HttpContext ctx)
    {
        ctx.Response.StatusCode = 400;
        if (!Form(ctx) || ctx.Request.Headers["X-Orphans-Client"] != "1") return;
        var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
        var verifier = form["verifier"].ToString();
        if (!Identifier(verifier)) return;
        string challenge = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string? name;
        lock (attempts)
        {
            if (!attempts.TryGetValue(challenge, out var a) || a.Expires <= DateTimeOffset.UtcNow) return;
            if (!a.Complete) { ctx.Response.StatusCode = 202; return; }
            attempts.Remove(challenge);
            name = a.Name;
        }
        if (name == null) { ctx.Response.StatusCode = 401; return; }
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        await ctx.Response.WriteAsync(name);
    }

    static Task Page(HttpContext ctx, Attempt a, string content)
    {
        ctx.Response.ContentType = "text/html; charset=utf-8";
        return ctx.Response.WriteAsync($$"""
            <!doctype html>
            <html lang="{{a.Tr("en", "tr")}}"><head>
            <meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>Orphans</title>
            <style>
            body { background:#171616;color:#eeeae4;max-width:30rem;margin:10vh auto;padding:1.25rem;font:1.1rem/1.5 system-ui,sans-serif }
            h1 { font:3.5rem Georgia,serif;letter-spacing:.08em;margin:0 }
            label,input { display:block;margin:1rem 0 .5rem }
            input { width:100%;box-sizing:border-box;background:#272422;color:inherit;border:1px solid #aaa;padding:.65rem;font:inherit }
            button,a { display:inline-block;padding:.7rem 1rem;background:#ece4d8;color:#211c1b;font:inherit;text-decoration:none;border:none;margin-top:1rem;cursor:pointer }
            :focus-visible { outline:3px solid #f4ae84;outline-offset:4px }
            </style></head>
            <body><main><h1>Orphans</h1>{{content}}</main></body></html>
            """);
    }
}
