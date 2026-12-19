namespace Overspot;

internal readonly record struct Presentation(string Status, string Title, string Subtitle, bool ShowSubtitle)
{
    internal static Presentation Create(State state, string title, string artist, bool showArtist)
    {
        string status = state switch
        {
            State.Playing => "Сейчас играет",
            State.Paused => "На паузе",
            State.Stopped => "Остановлено",
            State.Busy => "Смена трека…",
            State.Connecting => "Подключение…",
            State.Offline => "Spotify не запущен",
            State.Idle => "Нет воспроизведения",
            _ => "Сессия недоступна"
        };
        bool empty = title == "" && artist == "" && state is not (State.Playing or State.Paused);
        return new(status, title != "" ? title : empty ? "Spotify" : "Без названия",
            artist != "" ? artist : status, showArtist || empty);
    }

    internal static bool OpenOnClick(bool expanded, bool click) => click && !expanded;

    internal static double Height(bool controls, bool timeline, bool volume = false, bool editing = false) =>
        (controls ? (timeline ? 300 : 260) : (timeline ? 240 : 192)) + (volume ? 36 : 0) + (editing ? 132 : 0);
}
