using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Overspot;

internal sealed record Track(string Title, string Artist, BitmapSource? Art = null)
{
    internal static readonly Track Empty = new("", "");
    public bool HasText => Title != "" || Artist != "";
}
internal sealed record Snapshot(State State, Track Track, Capabilities Controls = default, Timeline? Time = null)
{
    public bool Playing => State == State.Playing;
    public bool Allows(Command command) => Controls.Resolve(command, Playing) != ActionKind.None;
}
internal static class Metadata
{
    public static async Task<GlobalSystemMediaTransportControlsSessionMediaProperties?> Read(Session session) =>
        await session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));

    public static Track Describe(GlobalSystemMediaTransportControlsSessionMediaProperties m) =>
        new(m.Title?.Trim() ?? "", (string.IsNullOrWhiteSpace(m.Artist) ? m.AlbumArtist : m.Artist)?.Trim() ?? "");

    public static async Task<BitmapSource?> Artwork(GlobalSystemMediaTransportControlsSessionMediaProperties properties)
    {
        try
        {
            var thumbnail = properties.Thumbnail;
            if (thumbnail == null) return null;
            using var input = await thumbnail.OpenReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));
            if (input.Size is 0 or > 12582912) return null;
            using var source = input.AsStreamForRead();
            using var data = new MemoryStream((int)input.Size);
            await source.CopyToAsync(data).WaitAsync(TimeSpan.FromSeconds(4));
            data.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 384;
            bitmap.StreamSource = data;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception e) { Log.Error("artwork", e); return null; }
    }
}
