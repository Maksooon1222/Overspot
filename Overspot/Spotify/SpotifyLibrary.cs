using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Overspot;

internal sealed class SpotifyError(string message, HttpStatusCode? status = null) : Exception(message)
{
    internal HttpStatusCode? Status { get; } = status;
}
internal sealed record Playlist(string Id, string Name, string? Image = null, string Snapshot = "");
internal sealed record LibraryTrack(string Uri, bool Liked);

internal sealed class SpotifyLibrary(HttpClient http, Func<bool, CancellationToken, Task<string>> access)
{
    private const string Root = "https://api.spotify.com/v1/";
    private DateTimeOffset retryAfter;
    private readonly SemaphoreSlim writes = new(1);
    private readonly Dictionary<string,(string Snapshot, string Song, bool Saved, long Verified)> known = new();
    private string? profileId;
    private List<Playlist>? choices;
    private long listedAt;
    internal void Reset()
    {
        known.Clear();
        profileId = null;
        choices = null;
    }

    private async Task<JsonElement> Send(HttpMethod method, string path, CancellationToken ct, string? add = null)
    {
        for (int attempt = 0; ; attempt++)
        {
            if (DateTimeOffset.UtcNow < retryAfter) throw new SpotifyError(Lang.Get("Limited"));
            ct.ThrowIfCancellationRequested();
            using var request = new HttpRequestMessage(method, Root + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await access(attempt != 0, ct));
            if (add != null) request.Content = method == HttpMethod.Delete
                ? JsonContent.Create(new { items = new[] { new { uri = add } } })
                : JsonContent.Create(new { uris = new[] { add } });
            ct.ThrowIfCancellationRequested();
            using var response = await http.SendAsync(request, ct);
            ct.ThrowIfCancellationRequested();
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized when attempt == 0: continue;
                case HttpStatusCode.Unauthorized: throw new SpotifyError(Lang.Get("Reconnect"));
                case HttpStatusCode.Forbidden: throw new SpotifyError(Lang.Get("Forbidden"));
                case HttpStatusCode.TooManyRequests:
                    retryAfter = response.Headers.RetryAfter?.Date ??
                        DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30));
                    throw new SpotifyError(Lang.Get("Limited"));
                case HttpStatusCode.NoContent: return default;
            }
            if (!response.IsSuccessStatusCode) throw new SpotifyError(Lang.Get("ApiError") + $" ({(int)response.StatusCode})", response.StatusCode);
            return method == HttpMethod.Get ? await response.Content.ReadFromJsonAsync<JsonElement>(ct) : default;
        }
    }

    private static JsonElement Field(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var field) ? field : default;
    private static string Text(JsonElement item, string key) =>
        Field(item, key) is { ValueKind: JsonValueKind.String } value ? value.GetString()! : "";
    private static bool ValidId(string id) => id.Length > 0 && id.All(char.IsAsciiLetterOrDigit);

    internal static bool Matches(string title, string artist, JsonElement item)
    {
        if (Text(item, "type") != "track" || Field(item, "is_local").ValueKind == JsonValueKind.True ||
            !ValidId(Text(item, "id")) || Text(item, "uri") != "spotify:track:" + Text(item, "id") ||
            string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist) ||
            !title.Equals(Text(item, "name").Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        var artists = Field(item, "artists");
        if (artists.ValueKind != JsonValueKind.Array) return false;
        var names = artists.EnumerateArray().Select(a => Text(a, "name").Trim()).Where(a => a != "").ToArray();
        return names.Contains(artist, StringComparer.OrdinalIgnoreCase) ||
            new[] { ", ", "; ", " & ", " / ", ",", ";", " • " }.Any(sep =>
                string.Join(sep, names).Equals(artist, StringComparison.OrdinalIgnoreCase));
    }

    internal async Task<LibraryTrack> Current(string title, string artist, CancellationToken ct, bool starting = false)
    {
        // Windows sometimes announces a track before the Spotify playback endpoint.
        // Only retry stale/empty metadata. Never retry writes or bypass rate limits.
        JsonElement item;
        for (int attempt = 0; ; attempt++)
        {
            var playing = await Send(HttpMethod.Get, "me/player/currently-playing", ct);
            item = Field(playing, "item");
            if (Matches(title.Trim(), artist.Trim(), item)) break;
            if (!starting || attempt >= 3) throw new SpotifyError(Lang.Get("Mismatch"));
            await Task.Delay(300 << attempt, ct);
        }
        string uri = Text(item, "uri");
        var liked = await Send(HttpMethod.Get, "me/library/contains?uris=" + Uri.EscapeDataString(uri), ct);
        if (liked.ValueKind != JsonValueKind.Array || liked.GetArrayLength() != 1) throw new JsonException();
        return new(uri, liked[0].GetBoolean());
    }

    internal async Task SetLiked(string uri, bool save, CancellationToken ct) =>
        await Send(save ? HttpMethod.Put : HttpMethod.Delete, "me/library?uris=" + Uri.EscapeDataString(uri), ct);

    // Build every page locally. A remote "next" link must never receive our bearer token.
    private async IAsyncEnumerable<JsonElement> Pages(string path, [EnumeratorCancellation] CancellationToken ct)
    {
        int offset = 0;
        while (true)
        {
            string query = $"{path}?limit={(path == "me/playlists" ? 50 : 100)}&offset={offset}";
            JsonElement page;
            if (path == "me/playlists") page = await Send(HttpMethod.Get, query, ct);
            else
            {
                // Some API versions do not accept the nested projection. Fall back
                // to the same items endpoint with its full schema, never a guessed write.
                try
                {
                    page = await Send(HttpMethod.Get, query + "&fields=next,items(item(uri,linked_from(uri)))", ct);
                    if (page.GetProperty("items").EnumerateArray().Any(x => x.ValueKind == JsonValueKind.Object &&
                        Field(x,"item").ValueKind == JsonValueKind.Undefined && Field(x,"track").ValueKind == JsonValueKind.Undefined))
                        page = await Send(HttpMethod.Get, query, ct);
                }
                catch (SpotifyError error) when (error.Status == HttpStatusCode.BadRequest)
                {
                    page = await Send(HttpMethod.Get, query, ct);
                }
            }
            var items = page.GetProperty("items");
            foreach (var entry in items.EnumerateArray()) yield return entry;
            if (page.GetProperty("next").ValueKind == JsonValueKind.Null) yield break;
            if (items.GetArrayLength() == 0) throw new JsonException();
            offset = checked(offset + items.GetArrayLength());
        }
    }

    private static string? Cover(JsonElement entry)
    {
        var images = Field(entry, "images");
        if (images.ValueKind != JsonValueKind.Array) return null;
        // Spotify returns widest first. Only retrieve public CDN thumbnails, without authentication.
        return images.EnumerateArray().Select(image => Text(image, "url")).LastOrDefault(link =>
            Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.IsDefaultPort && uri.UserInfo == "" && (uri.Host.EndsWith(".scdn.co", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.EndsWith(".spotifycdn.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.EndsWith(".spotifycdn.net", StringComparison.OrdinalIgnoreCase)));
    }

    internal async Task<string> Profile(CancellationToken ct)
    {
        string me = Text(await Send(HttpMethod.Get, "me", ct), "id");
        ct.ThrowIfCancellationRequested();
        return me != "" ? profileId = me : throw new SpotifyError(Lang.Get("NoAccount"));
    }

    internal async Task<List<Playlist>> Choices(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (choices != null && Environment.TickCount64 - listedAt < 15000) return choices;
        string me = profileId ?? await Profile(ct);
        var lists = new List<Playlist>();
        var ids = new HashSet<string>();
        await foreach (var entry in Pages("me/playlists", ct))
        {
            var id = Text(entry, "id");
            if (ValidId(id) && (Text(Field(entry, "owner"), "id") == me ||
                Field(entry, "collaborative").ValueKind == JsonValueKind.True) && ids.Add(id))
                lists.Add(new(id, Text(entry, "name"), Cover(entry), Text(entry, "snapshot_id")));
        }
        ct.ThrowIfCancellationRequested();
        listedAt = Environment.TickCount64;
        return choices = lists;
    }

    internal async Task<bool> Contains(Playlist list, string uri, CancellationToken ct, bool fresh = false)
    {
        if (!ValidId(list.Id)) throw new SpotifyError(Lang.Get("NoPlaylist"));
        ct.ThrowIfCancellationRequested();
        if (list.Snapshot != "" && known.TryGetValue(list.Id, out var cache) &&
            cache.Snapshot == list.Snapshot && cache.Song == uri &&
            (!fresh || Environment.TickCount64 - cache.Verified < 4000)) return cache.Saved;
        bool saved = false;
        await foreach (var entry in Pages($"playlists/{list.Id}/items", ct))
        {
            if (entry.ValueKind == JsonValueKind.Null) continue;
            var item = Field(entry, "item");
            if (item.ValueKind == JsonValueKind.Undefined) item = Field(entry, "track");
            if (item.ValueKind == JsonValueKind.Undefined ||
                (item.ValueKind == JsonValueKind.Object && Text(item, "uri") == "")) throw new JsonException();
            if (Text(item, "uri") == uri || Text(Field(item, "linked_from"), "uri") == uri)
            {
                saved = true;
                break;
            }
        }
        ct.ThrowIfCancellationRequested();
        if (list.Snapshot != "") known[list.Id] = (list.Snapshot, uri, saved, Environment.TickCount64);
        return saved;
    }

    internal async Task<bool> SetMembership(Playlist list, string uri, CancellationToken ct, bool save = true)
    {
        if (!await writes.WaitAsync(0, ct)) throw new SpotifyError(Lang.Get("InProgress"));
        try
        {
            if (await Contains(list, uri, ct, fresh: true) == save) return false;
            known.Remove(list.Id);
            await Send(save ? HttpMethod.Post : HttpMethod.Delete, $"playlists/{list.Id}/items", ct, uri);
            return true;
        }
        finally { writes.Release(); }
    }
}
