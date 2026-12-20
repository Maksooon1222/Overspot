namespace Overspot;

internal readonly record struct Presentation(string Status, string Title, string Subtitle, bool ShowSubtitle)
{
    internal static Presentation Create(State state, string title, string artist, bool showArtist)
    {
        string status = state switch
        {
            State.Playing => Lang.Get("Playing"),
            State.Paused => Lang.Get("Paused"),
            State.Stopped => Lang.Get("Stopped"),
            State.Busy => Lang.Get("Changing"),
            State.Connecting => Lang.Get("Connecting"),
            State.Offline => Lang.Get("Offline"),
            State.Idle => Lang.Get("Idle"),
            _ => Lang.Get("SessionError")
        };
        bool empty = title == "" && artist == "" && state is not (State.Playing or State.Paused);
        return new(status, title != "" ? title : empty ? (state is State.Offline or State.Connecting ? "Overspot" : "Spotify") : Lang.Get("Untitled"),
            artist != "" ? artist : status, showArtist || empty);
    }

    internal static bool OpenOnClick(bool expanded, bool click) => click && !expanded;

    internal static double Height(bool controls, bool timeline, bool volume = false, bool editing = false) =>
        (controls ? (timeline ? 300 : 260) : (timeline ? 240 : 192)) + (volume ? 36 : 0) + (editing ? 172 : 0);
}
