using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Orphans;

// Browser handoff with one short-lived verifier per attempt. Neither provider
// credentials nor the verifier appear in the browser URL or in room traffic.
internal static class Accounts
{
    static readonly object gate = new();
    static readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 4096
    };
    static string status = "unavailable", name;
    static CancellationTokenSource active;
    internal static string Status { get { lock (gate) return status; } }
    internal static string TakeName() { lock (gate) { var result = name; name = null; return result; } }

    internal static void Cancel()
    {
        lock (gate)
        {
            active?.Cancel();
            active = null;
            name = null;
            status = "unavailable";
        }
    }

    internal static void Start(string provider)
    {
        Cancel();
        string config = FileConfig.Read("accounts.txt");
        if (provider is not ("Epic" or "GameJolt") || !Uri.TryCreate(config, UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttps || origin.UserInfo != "" || origin.AbsolutePath != "/" ||
            origin.Query != "" || origin.Fragment != "" || origin.HostNameType is not
                (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)) return;
        string language = UI.Tr("en", "tr");
        var attempt = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        lock (gate) { active = attempt; status = "connecting"; }
        _ = Task.Run(() => Run(origin, provider, language, attempt));
    }

    static async Task<HttpResponseMessage> Post(Uri origin, string route, Dictionary<string, string> fields, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, route));
        request.Headers.Add("X-Orphans-Client", "1");
        request.Content = new FormUrlEncodedContent(fields);
        return await http.SendAsync(request, token).ConfigureAwait(false);
    }

    static async Task Run(Uri origin, string provider, string language, CancellationTokenSource attempt)
    {
        string result = null, outcome = "failed";
        try
        {
            var token = attempt.Token;
            string verifier = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            string challenge = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            using var response = await Post(origin, "/accounts/start", new()
            {
                ["provider"] = provider, ["challenge"] = challenge, ["lang"] = language
            }, token);
            if (response.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.NotFound)
            {
                outcome = "unavailable";
                return;
            }
            response.EnsureSuccessStatusCode();
            string id = await response.Content.ReadAsStringAsync(token);
            if (id.Length != 64 || Convert.FromHexString(id).Length != 32) return;
            token.ThrowIfCancellationRequested();
            var page = new Uri(origin, "/accounts/browser/" + id);
            using var browser = Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true });
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(2000, token);
                using var poll = await Post(origin, "/accounts/result", new() { ["verifier"] = verifier }, token);
                if (poll.StatusCode == HttpStatusCode.Accepted) continue;
                if (poll.StatusCode != HttpStatusCode.OK) return;
                result = Room.Clean(await poll.Content.ReadAsStringAsync(token));
                if (result.Length == 0) { result = null; return; }
                outcome = "ready";
                return;
            }
        }
        catch (Exception) { /* Do not log URLs, responses or secrets. */ }
        finally
        {
            lock (gate)
            {
                if (active == attempt) { status = outcome; name = result; active = null; }
            }
            attempt.Dispose();
        }
    }
}
