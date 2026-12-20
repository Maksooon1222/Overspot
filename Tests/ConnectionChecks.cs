using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Overspot;

internal sealed class ConnectionChecks : HttpMessageHandler
{
    private Func<HttpRequestMessage, Task<HttpResponseMessage>> respond = _ => throw new Exception("Unexpected request");
    private int calls;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        calls++;
        return respond(request);
    }

    private static HttpResponseMessage Body(string json, int status = 200) => new((HttpStatusCode)status)
        { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    internal static async Task Run(Action<bool,string> check)
    {
        using var fake = new ConnectionChecks();
        using var client = new HttpClient(fake);
        SpotifyLogin.Account? saved = null;
        var login = new SpotifyLogin(client, saved, data => saved = data);
        check(!login.Connected && fake.calls == 0, "no network request at startup without an account");
        try { await login.Token(false, default); throw new Exception("credentials needed"); }
        catch (SpotifyError) { check(fake.calls == 0,"disconnected API cannot issue requests"); }

        saved = new(new string('1',32), "mock-refresh");
        var restored = new SpotifyLogin(client, saved, data => saved = data);
        fake.respond = async request =>
        {
            string data = await request.Content!.ReadAsStringAsync();
            check(request.RequestUri!.AbsoluteUri == "https://accounts.spotify.com/api/token" &&
                request.Method == HttpMethod.Post && data.Contains("grant_type=refresh_token") &&
                data.Contains("refresh_token=mock-refresh") && !data.Contains("client_secret") &&
                request.Headers.Authorization == null,"PKCE refresh sends no secret or bearer token");
            return Body("""{"access_token":"one","refresh_token":"rotated","expires_in":3600}""");
        };
        check(restored.Connected && await restored.Token(false,default)=="one" && saved?.Refresh=="rotated",
              "restore, refresh and persist rotated token");
        check(await restored.Token(false,default)=="one" && fake.calls == 1, "reuse unexpired token");
        var restart = new SpotifyLogin(client,saved,data=>saved=data);
        fake.respond = async request =>
        {
            check((await request.Content!.ReadAsStringAsync()).Contains("refresh_token=rotated"), "use rotated token after restart");
            return Body("""{"access_token":"two","expires_in":1}""");
        };
        check(await restart.Token(false,default)=="two" && saved?.Refresh=="rotated", "retain refresh token when omitted");
        fake.respond = request => Task.FromResult(Body("""{"access_token":"three","expires_in":3600}"""));
        check(await restart.Token(false,default)=="three", "refresh before access token expiry");
        fake.respond = request => Task.FromResult(Body("""{"error":"invalid_grant"}""",400));
        try { await restart.Token(true,default); throw new Exception("invalid grant accepted"); }
        catch (SpotifyError) { check(!restart.Connected && saved == null, "revoked token clears local credentials"); }

        var delay = new TaskCompletionSource<HttpResponseMessage>();
        fake.respond = request => delay.Task;
        login = new SpotifyLogin(client,new(new string('2',32),"test"),data=>saved=data);
        var inFlight = login.Token(false,default);
        login.Disconnect();
        delay.SetResult(Body("""{"access_token":"late","refresh_token":"stale","expires_in":3600}"""));
        try { await inFlight; throw new Exception("late response used"); }
        catch (OperationCanceledException) { check(!login.Connected && saved==null,"disconnect prevents a late refresh from restoring credentials"); }

        var api = new SpotifyLibrary(client,(_,_)=>Task.FromResult("fixture"));
        fake.respond = request=>throw new HttpRequestException("offline");
        try { await api.Current("Song","Artist",default); throw new Exception("false success"); }
        catch (HttpRequestException) { check(true,"offline read reports failure"); }
        fake.respond = request=>Task.FromResult(Body("{}",503));
        try { await api.SetLiked("spotify:track:fixture",true,default); throw new Exception("false success"); }
        catch (SpotifyError) { check(true,"503 never confirms a save"); }

        delay = new TaskCompletionSource<HttpResponseMessage>();
        fake.respond = request => delay.Task;
        using var song = new CancellationTokenSource();
        var old = api.Current("Song","Artist",song.Token);
        var count = fake.calls;
        song.Cancel();
        delay.SetResult(Body("""{"item":{"type":"track","name":"Song","id":"T","uri":"spotify:track:T","artists":[{"name":"Artist"}]}}"""));
        try { await old; throw new Exception("old response accepted"); }
        catch (OperationCanceledException) { check(fake.calls==count,"discard in-flight response after track switch"); }

        var list = new Playlist("L","Плейлист",null,"A");
        const string uri = "spotify:track:T";
        delay = new TaskCompletionSource<HttpResponseMessage>();
        var pending = api.SetMembership(list,uri,default);
        count = fake.calls;
        try { await api.SetMembership(list,uri,default); throw new Exception("concurrent save accepted"); }
        catch (SpotifyError) { check(fake.calls == count,"overlapping add suppressed"); }
        delay.SetResult(Body("""{"items":[{"item":{"uri":"spotify:track:T"}}],"next":null}"""));
        check(!await pending && await api.Contains(list,uri,default) && fake.calls==count,"existing playlist item and snapshot reuse");
        fake.respond = request=>Task.FromResult(Body("""{"items":[],"next":null}"""));
        check(!await api.Contains(list with { Snapshot = "B" },uri,default) && fake.calls==count+1, "new playlist version refreshes membership");
        api.Reset();
        check(!await api.Contains(list with { Snapshot = "B" },uri,default) && fake.calls==count+2, "account switch clears membership cache");
        count = fake.calls;
        fake.respond = request => Task.FromResult(Body("{}",201));
        check(await api.SetMembership(list with { Snapshot = "B" },uri,default) && fake.calls==count+1,"fresh versioned check permits one request for add");
        fake.respond = request=>Task.FromResult(Body("""{"items":[{"item":{"uri":"spotify:track:T"}}],"next":null}"""));
        check(await api.Contains(list with { Snapshot="B" },uri,default) && fake.calls==count+2,"after mutation invalidate old state and verify again");
    }
}
