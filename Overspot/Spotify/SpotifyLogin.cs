using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Overspot;

internal sealed class SpotifyLogin
{
    internal sealed record Account(string ClientId, string Refresh);
    private readonly Action<Account?> persist;
    private readonly HttpClient client;
    internal const string Redirect = "http://127.0.0.1:43821/callback";
    private const string Scopes = "user-read-currently-playing user-library-read user-library-modify " +
        "playlist-read-private playlist-read-collaborative playlist-modify-private playlist-modify-public";
    internal static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(15) };
    private Account? account;
    private string token = "";
    private DateTimeOffset expiry;
    private readonly SemaphoreSlim renew = new(1);
    internal bool Connected => account != null;

    internal SpotifyLogin(HttpClient client, Account? saved, Action<Account?> persist)
    {
        this.client = client;
        this.persist = persist;
        if (saved != null && !string.IsNullOrWhiteSpace(saved.Refresh) && ValidId(saved.ClientId))
            account = saved;
    }

    private static bool ValidId(string? id) => id is { Length: 32 } && id.All(char.IsAsciiHexDigit);

    internal void Disconnect()
    {
        persist(null);
        account = null;
        token = "";
        expiry = default;
    }

    private static string Encode(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+','-').Replace('/','_');

    internal async Task Login(string id, CancellationToken ct)
    {
        if (!ValidId(id)) throw new SpotifyError(Lang.Get("CheckId"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var verifier = Encode(RandomNumberGenerator.GetBytes(48));
        var challenge = Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Encode(RandomNumberGenerator.GetBytes(32));
        string url = $"https://accounts.spotify.com/authorize?client_id={id}&response_type=code" +
            $"&redirect_uri={Uri.EscapeDataString(Redirect)}&scope={Uri.EscapeDataString(Scopes)}" +
            $"&state={state}&code_challenge_method=S256&code_challenge={challenge}&show_dialog=true";
        string code;
        using (var server = new TcpListener(IPAddress.Loopback, new Uri(Redirect).Port))
        {
            server.ExclusiveAddressUse = true;
            server.Start();
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            code = await SpotifyCallback.Receive(server, state, timeout.Token);
        }
        await Exchange(new() { ["client_id"] = id, ["grant_type"] = "authorization_code",
            ["code"] = code, ["redirect_uri"] = Redirect, ["code_verifier"] = verifier }, null, timeout.Token);
    }

    internal async Task<string> Token(bool force, CancellationToken ct)
    {
        await renew.WaitAsync(ct);
        try
        {
            var previous = account ?? throw new SpotifyError(Lang.Get("LoginTip"));
            if (force || expiry <= DateTimeOffset.UtcNow)
                await Exchange(new() { ["client_id"] = previous.ClientId, ["grant_type"] = "refresh_token",
                    ["refresh_token"] = previous.Refresh }, previous, CancellationToken.None);
            ct.ThrowIfCancellationRequested();
            return token;
        }
        finally { renew.Release(); }
    }

    private async Task Exchange(Dictionary<string,string> values, Account? previous, CancellationToken ct)
    {
        using var form = new FormUrlEncodedContent(values);
        using var response = await client.PostAsync("https://accounts.spotify.com/api/token", form, ct);
        ct.ThrowIfCancellationRequested();
        if (!ReferenceEquals(account, previous)) throw new OperationCanceledException();
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
        {
            if (previous != null) Disconnect();
            throw new SpotifyError(previous == null ? Lang.Get("CheckRedirect") : Lang.Get("LoginAgain"));
        }
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        ct.ThrowIfCancellationRequested();
        if (!ReferenceEquals(account, previous)) throw new OperationCanceledException();
        string? refresh = json.TryGetProperty("refresh_token", out var r) ? r.GetString() : previous?.Refresh;
        if (string.IsNullOrEmpty(refresh)) throw new SpotifyError(Lang.Get("RepeatLogin"));
        var next = new Account(values["client_id"], refresh);
        var access = json.GetProperty("access_token").GetString() ?? throw new JsonException();
        int lifetime = json.GetProperty("expires_in").GetInt32();
        if (next != previous) persist(next);
        account = next;
        token = access;
        expiry = DateTimeOffset.UtcNow.AddSeconds(lifetime - 60);
    }
}
