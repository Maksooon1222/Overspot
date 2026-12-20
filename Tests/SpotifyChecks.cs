using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Overspot;

internal sealed class SpotifyChecks : HttpMessageHandler
{
    private readonly Queue<(string Request, int Code, string Body)> replies = new();
    private readonly List<string> keys = new();
    private string? payload;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var step = replies.Dequeue();
        var actual = $"{request.Method} {request.RequestUri}";
        if (step.Request != actual.Replace("https://api.spotify.com/v1/", "") ||
            request.RequestUri?.Host != "api.spotify.com") throw new Exception(actual);
        keys.Add(request.Headers.Authorization!.Parameter!);
        if (request.Content != null) payload = await request.Content.ReadAsStringAsync(ct);
        return new HttpResponseMessage((HttpStatusCode)step.Code)
            { Content = new StringContent(step.Body, Encoding.UTF8, "application/json") };
    }

    internal static async Task Run(Action<bool,string> check)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        async Task<string> Callback(string path)
        {
            using var client = new TcpClient();
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
            var stream = client.GetStream();
            var data = Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: {listener.LocalEndpoint}\r\n\r\n");
            await stream.WriteAsync(data, timeout.Token);
            using var reader = new System.IO.StreamReader(stream);
            return await reader.ReadToEndAsync(timeout.Token);
        }
        var result = SpotifyCallback.Receive(listener, "expected", timeout.Token);
        await Callback("/callback?state=other&code=ignored");
        await Callback("/unrelated?state=expected&code=ignored");
        check(!result.IsCompleted, "callback ignores different state and path");
        var reply = await Callback("/callback?code=test%2Bcode&state=expected");
        check(await result == "test+code" && reply.Contains("200 OK") && !reply.Contains("test+code"), "loopback handles browser redirect without leaking code");
        var denied = SpotifyCallback.Receive(listener, "expected", timeout.Token);
        await Callback("/callback?error=access_denied&state=expected");
        try { await denied; throw new Exception("denied login accepted"); }
        catch (SpotifyError) { check(true, "authorization declined"); }
        listener.Stop();
        using var fake = new SpotifyChecks();
        using var http = new HttpClient(fake);
        var api = new SpotifyLibrary(http, (renew, ct) => Task.FromResult(renew ? "renewed" : "first"));
        const string playing = "GET me/player/currently-playing";
        const string uri = "spotify:track:abc123";
        const string item = """{"type":"track","uri":"spotify:track:abc123","name":"Трек","artists":[{"name":"A"},{"name":"B"}],"id":"abc123"}""";
        const string body = "{\"item\":" + item + "}";
        const string library = "me/library?uris=spotify%3Atrack%3Aabc123";
        bool Test(string artist, string text) => SpotifyLibrary.Matches("Трек", artist, JsonSerializer.Deserialize<JsonElement>(text));
        check(Test("A",item) && Test("A, B",item) && Test("A & B",item), "GSMTC artists match Spotify");
        check(!Test("",item) && !Test("Other",item) && !Test("A",item.Replace("Трек","Трек 2")), "reject stale track metadata");
        check(!Test("A",item.Replace("track","episode")) && !Test("A",item.Replace("{\"type\"", "{\"is_local\":true,\"type\"")), "exclude local music and podcasts");
        check(!Test("A",item.Replace("spotify:track:abc123","spotify:track:wrong")), "URI must match track id");
        fake.replies.Enqueue((playing, 401, ""));
        fake.replies.Enqueue((playing, 200, body));
        fake.replies.Enqueue(("GET me/library/contains?uris=spotify%3Atrack%3Aabc123", 200, "[false]"));
        var track = await api.Current("Трек","A",default);
        check(!track.Liked && track.Uri == uri && fake.keys[1]=="renewed", "refresh on 401 and read liked state");
        fake.replies.Enqueue(("PUT "+library, 200,""));
        fake.replies.Enqueue(("DELETE "+library, 200,""));
        await api.SetLiked(uri,true,default);
        await api.SetLiked(uri,false,default);
        check(fake.replies.Count==0, "like and unlike use encoded library URI");
        fake.replies.Enqueue(("GET me",200,"""{"id":"me"}"""));
        fake.replies.Enqueue(("GET me/playlists?limit=50&offset=0",200,
            """{"next":"https://invalid.example","items":[{"owner":{"id":"me"},"id":"own","name":"Я","images":[{"url":"https://i.scdn.co/image/test"}]},{"owner":{"id":"other"},"id":"skip"}]}"""));
        fake.replies.Enqueue(("GET me/playlists?limit=50&offset=2",200,
            """{"next":null,"items":[{"owner":{"id":"other"},"id":"group","collaborative":true,"name":"Мы","images":[{"url":"https://example.com/image/test"}]}]}"""));
        var lists = await api.Choices(default);
        check(ReferenceEquals(lists, await api.Choices(default)), "reopen within 15 seconds without profile or playlist requests");
        check(lists.Select(p=>p.Id).SequenceEqual(new[]{"own","group"}), "owned and collaborative playlists, pagination and host isolation");
        fake.replies.Enqueue(("GET playlists/own/items?limit=100&offset=0&fields=next,items(item(uri,linked_from(uri)))",200,
            """{"next":"more","items":[{"item":null}]}"""));
        fake.replies.Enqueue(("GET playlists/own/items?limit=100&offset=1&fields=next,items(item(uri,linked_from(uri)))",200,
            """{"next":null,"items":[{"item":{"uri":"spotify:track:abc123"}}]}"""));
        check(!await api.SetMembership(lists[0],uri,default) && fake.payload==null, "no duplicate on page two");
        fake.replies.Enqueue(("GET playlists/group/items?limit=100&offset=0&fields=next,items(item(uri,linked_from(uri)))",200,
            """{"next":null,"items":[]}"""));
        fake.replies.Enqueue(("POST playlists/group/items",201,"{}"));
        check(await api.SetMembership(lists[1],uri,default) && fake.payload=="""{"uris":["spotify:track:abc123"]}""", "selected playlist gets only the requested song");
        check(lists[0].Name == "Я" && lists[0].Image == "https://i.scdn.co/image/test" && lists[1].Image == null, "playlist names kept intact, thumbnails restricted to CDN");
        fake.replies.Enqueue(("GET playlists/own/items?limit=100&offset=0&fields=next,items(item(uri,linked_from(uri)))",400,"{}"));
        fake.replies.Enqueue(("GET playlists/own/items?limit=100&offset=0",200,
            """{"next":null,"items":[{"item":{"uri":"spotify:track:other","linked_from":{"uri":"spotify:track:abc123"}}}]}"""));
        check(await api.Contains(lists[0],uri,default), "projection fallback and relinked playlist song");
        const string page = "GET playlists/group/items?limit=100&offset=0&fields=next,items(item(uri,linked_from(uri)))";
        const string present = """{"next":null,"items":[{"item":{"uri":"spotify:track:abc123"}}]}""";
        fake.replies.Enqueue((page,200,present));
        fake.replies.Enqueue(("DELETE playlists/group/items",200,"{}"));
        check(await api.SetMembership(lists[1],uri,default,false) && fake.payload=="""{"items":[{"uri":"spotify:track:abc123"}]}""","DELETE selected playlist with items body");
        fake.replies.Enqueue((page,200,"""{"next":null,"items":[]}"""));
        check(!await api.SetMembership(lists[1],uri,default,false),"already removed skips duplicate deletion");
        fake.replies.Enqueue((page,200,present));
        fake.replies.Enqueue(("DELETE playlists/group/items",403,"{}"));
        try { await api.SetMembership(lists[1],uri,default,false); throw new Exception("unconfirmed deletion"); }
        catch (SpotifyError) { check(fake.replies.Count==0,"permission failure does not confirm removal"); }
        foreach (bool liked in new[] {true,false})
        {
            fake.replies.Enqueue((playing,200,body));
            fake.replies.Enqueue(("GET me/library/contains?uris=spotify%3Atrack%3Aabc123",200, liked ? "[true]" : "[false]"));
            check((await api.Current("Трек","A",default)).Liked==liked, $"read external favorite change to {liked}");
        }
        fake.replies.Enqueue((playing,200,body.Replace("Трек","Старая песня")));
        fake.replies.Enqueue((playing,204,""));
        fake.replies.Enqueue((playing,200,body));
        fake.replies.Enqueue(("GET me/library/contains?uris=spotify%3Atrack%3Aabc123",200,"[true]"));
        check((await api.Current("Трек","A",default,true)).Liked && fake.replies.Count==0, "new track resolves after stale playback and 204 without waiting for periodic sync");
        using var stop = new CancellationTokenSource();
        fake.replies.Enqueue((playing,204,""));
        var pendingLookup = api.Current("Трек","A",stop.Token,true);
        stop.Cancel();
        try { await pendingLookup; throw new Exception("stale lookup"); }
        catch(OperationCanceledException) { check(fake.replies.Count==0,"switch cancels pending metadata retry"); }
        foreach (var code in new[]{204,403,429})
        {
            fake.replies.Enqueue((playing,code,""));
            try { await api.Current("Трек","A",default); throw new Exception("unexpected success"); }
            catch (SpotifyError) { check(fake.replies.Count==0, $"no write after Spotify {code}"); }
        }
        try { await api.SetLiked(uri,true,default); throw new Exception("missing backoff"); }
        catch (SpotifyError) { check(true,"quota backoff blocks follow-up writes"); }
        var cancelApi = new SpotifyLibrary(http, (_,_)=>Task.FromResult("token"));
        try { await cancelApi.SetLiked(uri,true,new CancellationToken(true)); throw new Exception("write survived track change"); }
        catch (OperationCanceledException) { check(true,"cancelled write skipped"); }
    }
}
