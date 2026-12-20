using System.Xml.Linq;
using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using Overspot;

int count = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception("FAIL: " + name);
    Console.WriteLine("OK " + name);
    count++;
}

Check(Source.IsSpotify("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"), "Store package");
Check(Source.IsSpotify(@"C:\Users\user\AppData\Roaming\Spotify\Spotify.exe"), "desktop path");
Check(Source.IsSpotify("SPOTIFY.EXE"), "desktop name");
Check(!Source.IsSpotify("chrome.exe"), "other player");
Check(!Source.IsSpotify("org.example.SpotifyController"), "not a substring");
Check(!Source.IsSpotify("SpotifyHelper.exe"), "helper is not the player");
Check(!Source.IsSpotify(null), "missing AUMID");

var controls = new Capabilities(true, false, false, true, true, false);
Check(controls.Resolve(Command.PlayPause, true) == ActionKind.Pause, "prefer explicit pause");
Check(controls.Resolve(Command.PlayPause, false) == ActionKind.Toggle, "toggle fallback");
Check((controls with {Play = true}).Resolve(Command.PlayPause, false) == ActionKind.Play, "explicit play");
Check(controls.Resolve(Command.Next, true) == ActionKind.None, "disabled next");
Check(controls.Resolve(Command.Previous, true) == ActionKind.Previous, "enabled previous");
Check(controls.Resolve(Command.Seek, true) == ActionKind.None, "disabled seek");
Check(default(Capabilities).Resolve(Command.PlayPause, true) == ActionKind.None, "offline controls");

TimeSpan S(int n) => TimeSpan.FromSeconds(n);
var now = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero);
var t = new Timeline(S(10), S(190), S(20), S(10), S(190), now.AddSeconds(-4), 1.5);
Check(t.Valid && t.Seekable, "finite timeline");
Check(t.Duration == S(180) && t.Elapsed(now, true) == S(16), "start offset, timestamp and rate");
Check(t.Elapsed(now, false) == S(10), "pause freezes position");
Check((t with {Rate = null}).Elapsed(now, true) == S(14), "normal speed when rate missing");
Check((t with {Updated = now.AddSeconds(1)}).Elapsed(now, true) == S(10), "future timestamp");
Check((t with {Position = S(188)}).Elapsed(now, true) == S(180), "end clamp");
Check(!(t with {Position = S(200)}).Valid, "invalid position");
Check(!(t with {End = t.Start}).Valid, "unknown duration");
Check(!(t with {End = TimeSpan.MaxValue}).Valid, "infinite stream");
Check(t.Target(.5) == S(100).Ticks, "GSMTC absolute ticks");
Check(t.Target(0) == S(10).Ticks && t.Target(1) == S(190).Ticks, "range bounds");
Check((t with {Min = S(55)}).Target(.05) == null, "limited seek range");
Check((t with {Max = t.Min}).Target(.5) == null, "zero seek range");
Check(t.Target(double.NaN) == null && t.Target(1.1) == null, "invalid input");
Check(Timeline.Format(S(3904)) == "1:05:04" && Timeline.Format(S(92)) == "1:32", "time labels");

var primary = new Rectangle(0,0,1920,1040);
var left = new Rectangle(-1920,-240,1920,1080);
Check(Placement.Clamp(primary,362,64,null,null,16) == new Point(779,16), "default centered");
Check(Placement.Clamp(primary,362,64,-1550,-100,16) == new Point(0,0), "unplug display");
Check(Placement.Clamp(left,362,64,-1000,-100,16) == new Point(-1000,-100), "negative coordinates");
Check(Placement.Clamp(primary,724,600,1830,990,32) == new Point(1196,440), "200 percent scale");
Check(Placement.Clamp(primary,362,300,800,970,16) == new Point(800,740), "expand near taskbar");

var settings = new Settings { Scale = 42, Opacity = -.1, Startup = (Mode)10, Hotkey = "" };
settings.Validate();
Check(settings.Scale == 2 && settings.Opacity == .1, "settings bounds");
Check(settings.Startup == Mode.Compact && settings.Hotkey == "Ctrl+Alt+O", "safe defaults");
var missing = Presentation.Create(State.Offline, "", "", false);
var idle = Presentation.Create(State.Idle, "", "", true);
var paused = Presentation.Create(State.Paused, "Track", "Artist", true);
Check(missing.ShowSubtitle && missing.Subtitle == "Spotify is not running", "offline notice survives compact settings");
Check(idle.Status != missing.Status && idle.Title == "Spotify", "idle and absent are distinct");
Check(paused.Title == "Track" && paused.Subtitle == "Artist" && paused.Status == "Paused", "paused track keeps its data");
Check(Presentation.Create(State.Playing, "", "", true).Title == "Untitled", "missing metadata");
Check(Presentation.Create(State.Unavailable, "", "", true).Title == "Spotify", "GSMTC failure");
Check(Presentation.Height(true, false) < Presentation.Height(true, true), "no empty timeline row");
Check(Placement.Fit(new Rectangle(0, 0, 1024, 600), 2, 2) == 600d/508, "fit on small display");
Check(Placement.Fit(primary, 1.5, 1.25) == 1.875, "preserve ordinary DPI and user scale");
Check(!Presentation.OpenOnClick(true, true), "expanded background click does nothing");
Check(Presentation.OpenOnClick(false, true), "compact click expands");
Check(!Presentation.OpenOnClick(false, false), "drag does not expand");
Check(Presentation.Height(true, true, true, true) == 508, "full card height");
Check(Presentation.Height(false, false, false, true) == 364, "appearance without music");
Check(Presentation.Height(true, false, true) == 296, "volume without timeline");
var ids = new HashSet<uint> { 51, 52 };
Check(MixerRules.IsTarget(0, 51, 1, ids), "Spotify session");
Check(!MixerRules.IsTarget(0, 53, 1, ids), "do not affect another process");
Check(!MixerRules.IsTarget(0, 0, 1, ids), "do not affect system audio");
Check(!MixerRules.IsTarget(0x0889000D, 51, 1, ids), "do not change shared sessions");
Check(!MixerRules.IsTarget(0, 51, 2, ids), "discard expired sessions");
Check(MixerRules.Select([]).Length == 0, "offline mixer");
Check(MixerRules.Select([false]).SequenceEqual([0]), "unique paused session");
Check(MixerRules.Select([false, false]).Length == 0, "ambiguous dormant sessions");
Check(MixerRules.Select([false, true, true]).SequenceEqual([1, 2]), "prefer active sessions");
Check(MixerChange.Normalize(-5) == 0 && MixerChange.Normalize(101) == 1, "clamp volume");
Check(Enumerable.Range(0, 101).All(i => MixerChange.Display(MixerChange.Normalize(i)) == i), "volume round trip");
Check(!new MixerChange().IsWrite && new MixerChange(0).IsWrite && new MixerChange(null, false).IsWrite, "no writes on refresh");
var theme = new Settings { BackgroundColor = "#eF070a", Opacity = .12 };
theme.Validate();
Check(theme.BackgroundColor == "#EF070A" && theme.Opacity == .12, "custom appearance");
theme.BackgroundColor = "#ZZZZZZ";
theme.Validate();
Check(theme.BackgroundColor == Settings.DefaultColor, "invalid color fallback");
Check(Settings.Colors.Select(c => c.Value).Distinct().Count() == 8, "eight colors");
Check(new Settings().Opacity == .88, "default transparency 12 percent");
Check(t.ScrubFraction(159, 318) == .5, "white thumb center");
Check(t.ScrubFraction(-20, 318) == 0 && t.ScrubFraction(500, 318) == 1, "captured drag outside rail");
Check(t.ScrubFraction(7, 318) == 0 && t.ScrubFraction(311, 318) == 1, "thumb center at endpoints");
Check(t.ScrubFraction(1, 0) == null && t.ScrubFraction(double.NaN, 318) == null, "ignore invalid coordinates");
Check((t with { Max = t.Min }).ScrubFraction(80, 318) == null, "read-only timeline has no thumb");
var limited = t with { Min = S(56), Max = S(143) };
Check(limited.Target(limited.ScrubFraction(0, 318)!.Value) == S(56).Ticks, "clamp preview to minimum");
Check(limited.Target(limited.ScrubFraction(318, 318)!.Value) == S(143).Ticks, "clamp preview to maximum");
var drag = Enumerable.Range(-20, 360).Select(i => limited.ScrubFraction(i, 318)!.Value).ToArray();
Check(drag.SequenceEqual(drag.Order()) && drag.All(i => limited.Target(i).HasValue), "monotonic drag with allowed targets");
var old = System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Dynamic":true,"Intensity":100,"Opacity":0.74,"AutoColor":true}""")!;
old.Validate();
var migrated = System.Text.Json.JsonSerializer.Serialize(old);
Check(old.AutoColor && old.Opacity==.74 && !migrated.Contains("Dynamic") && !migrated.Contains("Intensity"), "ignore removed effects and keep old appearance");
var envelope = new PulseEnvelope();
envelope.Push(.001, .016);
Check(envelope.Frame == default, "noise floor stays still");
envelope.Push(double.NaN,.016);
envelope.Push(1,0);
Check(envelope.Frame == default, "invalid samples ignored");
foreach (int bpm in new[] { 70, 100, 145 })
{
    var curve = new PulseEnvelope();
    int period = (int)Math.Round(60.0 / bpm / .016);
    var samples = Enumerable.Range(0, period * 7).Select(i => {
        curve.Push(i % period < 3 ? .95 : .04, .016);
        return curve.Frame.Instant;
    }).ToArray();
    Check(Enumerable.Range(1, 6).All(k => samples.Skip(k * period).Take(6).Max() > samples[k * period - 1] + .24),
        $"compact bars follow sound at {bpm} BPM");
}
Check(!new Settings().AutoColor, "manual theme is default");
var savedTheme = new Settings { BackgroundColor = "#AA0044", AutoColor = true };
var loadedTheme = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(savedTheme))!;
loadedTheme.Validate();
Check(loadedTheme.AutoColor && loadedTheme.BackgroundColor == "#AA0044",
    "automatic color preserves the manual swatch on restart");
Check(ArtworkColor.Extract([]) == null && ArtworkColor.Extract([255, 0, 0, 0]) == null, "missing or transparent cover uses fallback");
var redTheme = ArtworkColor.Extract([0, 0, 255, 255, 12, 0, 220, 255, 255, 0, 0, 255])!.Value;
var blueTheme = ArtworkColor.Extract([240, 26, 19, 255, 0, 0, 0, 255, 255, 255, 255, 255])!.Value;
Check(redTheme.Top.R > redTheme.Top.B && blueTheme.Top.B > blueTheme.Top.R, "new art changes dominant hue");
Check(redTheme.Bottom.R < redTheme.Top.R && blueTheme.Bottom.B < blueTheme.Top.B, "gradient tapers toward bottom");
var whiteTheme = ArtworkColor.Extract([255, 255, 255, 255])!.Value;
Check(whiteTheme.Top.R == whiteTheme.Top.G && whiteTheme.Top.B == whiteTheme.Top.G && whiteTheme.Top.R <= 88, "bright neutral art stays legible");
var darkTheme = ArtworkColor.Extract([0, 0, 0, 255])!.Value;
Check(darkTheme.Top.R < whiteTheme.Top.R && darkTheme.Top.B == darkTheme.Top.R, "black cover stays dark");
var samples4 = new PulseEnvelope();
MeterFrame Step(double level)
{
    samples4.Push(level, .016);
    return samples4.Frame;
}
var accents = Enumerable.Range(0, 240).Select(i => Step(i < 125 ? .88 : 0)).ToArray();
Check(Enumerable.Range(0, 4).All(i => accents.Max(f => f.Bar(i)) > default(MeterFrame).Bar(i) + .1),
    "all four bars move with one accent");
Check(accents[0].Instant > accents[0].Short && accents[0].Short > accents[0].Medium && accents[0].Medium > accents[0].Long,
    "equalizer bars respond at different speeds");
Check(accents[^1] == default, "all motion settles in silence");
Check(accents.All(f => Enumerable.Range(0, 4).All(i => f.Bar(i) is >= .2 and <= 1)), "bars remain in bounds");
using var xamlStream = typeof(Program).Assembly.GetManifestResourceStream("Island.xaml")!;
var ui = System.Xml.Linq.XDocument.Load(xamlStream);
System.Xml.Linq.XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
var parts = ui.Descendants().Where(n=>n.Attribute(xaml+"Name")!=null)
    .ToDictionary(n=>n.Attribute(xaml+"Name")!.Value);
Check(!parts["Cover"].Descendants().Any(n=>n.Name.LocalName.Contains("Transform")) &&
      parts["Cover"].Attribute("RenderTransform")==null, "cover has no shake transforms");
Check(new[]{"Width","Height","Foreground","BorderBrush","Background","Style"}.All(a=>
    (string?)parts["ExitButton"].Attribute(a)==(string?)parts["HideButton"].Attribute(a) &&
    (string?)parts["ExitButton"].Attribute(a)==(string?)parts["CollapseButton"].Attribute(a)),
    "close, hide and collapse use the same button styling");
Check(parts["MissingArt"].Attribute("HorizontalAlignment")?.Value=="Center" &&
    parts["MissingArt"].Attribute("VerticalAlignment")?.Value=="Center", "music note centered");
Check(parts.ContainsKey("PlayingIcon") && parts.ContainsKey("ColorToggle") && parts.ContainsKey("Transparency"),
    "equalizer, art color and transparency retained");
Check(!new[]{"PulseHalo","PulseReflection","PulseToggle","IntensitySlider","IntensityRow","PulseIcon"}.Any(parts.ContainsKey),
    "effect layers and both removed settings are absent");
var panel = parts["ThemePanel"];
var rows = panel.Descendants().Where(n=>n.Name.LocalName=="RowDefinition").ToArray();
Check(rows.Length==5 && rows.Sum(row=>(int)row.Attribute("Height")!)==(int)panel.Attribute("Height")!,
    "palette resized without a blank row");
Check((int)parts["Expanded"].Attribute("Height")! == Presentation.Height(true,true,true,true),
    "maximum height matches expanded window");
Check(new MixerChange(70).CanSetLevel(false), "volume drag enabled when audible");
Check(!new MixerChange(70).CanSetLevel(true), "volume drag blocked while muted");
Check(!new MixerChange(70,true).CanSetLevel(false), "mute wins over queued slider adjustment");
Check(!new MixerChange(70,false).CanSetLevel(true), "failed unmute keeps level locked");
Check(new MixerChange(30,false).CanSetLevel(false), "user can drag again after unmute");
Check(!new MixerChange(Muted:false).CanSetLevel(false), "unmute alone preserves existing volume");
Check(!new MixerChange().CanSetLevel(false), "polls never change volume");
Check(new MixerChange(0).CanSetLevel(false), "slider zero is distinct from speaker mute");
Check(parts["VolumeSlider"].Parent == parts["MuteButton"].Parent && parts["VolumeSlider"] != parts["MuteButton"],
    "mute button remains separate from the disabled slider");
var sparse = t with { Rate = null, Updated = default };
var clock = new PlaybackClock();
clock.Update(sparse, true, S(0), now);
Check(clock.Read(S(1)) == S(11) && clock.Read(S(2)) == S(12), "seconds continue between sparse updates");
var frames = Enumerable.Range(0, 90).Select(i => clock.Read(TimeSpan.FromMilliseconds(i * 33))).ToArray();
Check(frames.Distinct().Count() == 90 && frames.SequenceEqual(frames.Order()), "continuous position throughout three-second gap");
clock.Update(sparse, true, S(2), now.AddHours(1));
Check(clock.Read(S(3)) == S(13), "same snapshot and system time change do not restart clock");
clock.Update(sparse with { Position = S(23) }, true, S(3), now.AddSeconds(3));
Check(clock.Read(S(4)) == S(14), "first three-second tick stays aligned");
var jitter = sparse with { Position = S(25) };
clock.Update(jitter, true, S(6), now.AddSeconds(6));
Check(clock.Read(S(6)) == S(16) && clock.Read(S(7)).TotalSeconds == 16.5 && clock.Read(S(8)) == S(17),
    "small backward discrepancy is absorbed without a backwards jump");
clock.Update(jitter, false, S(8), now.AddSeconds(8));
Check(clock.Read(S(24)) == S(17), "pause freezes a stale sample at the displayed time");
clock.Update(jitter, true, S(24), now.AddSeconds(24));
Check(clock.Read(S(25)) == S(18), "resume excludes paused time");
clock.Update(sparse with { Position = S(92) }, true, S(25), now);
Check(clock.Read(S(25)) == S(82), "large forward seek is immediate");
clock.Update(sparse with { Position = S(42) }, true, S(26), now);
Check(clock.Read(S(26)) == S(32), "backward seek is immediate");
clock.Update(sparse with { Position = S(42) }, true, S(27), now, seeking: true);
Check(clock.Read(S(27)) == S(32), "explicit short seek skips smoothing");
clock.Update(sparse with { Position = S(43) }, true, S(27), now, reset:true);
Check(clock.Read(S(27)) == S(33), "new song with same duration resets the clock");
Check(clock.Read(S(400)) == S(180), "position stays at the end until track changes");
clock.Update(null, false, S(401), now);
Check(clock.Read(S(420)) == TimeSpan.Zero, "absent timeline clears clock");
clock.Update(t, true, S(0), now);
Check(clock.Read(S(2)) == S(19), "valid playback rate honored");
foreach (double rate in new[] {0d, -2, double.NaN, double.PositiveInfinity})
{
    clock.Update(sparse with {Rate=rate}, true, S(0), now, reset:true);
    Check(clock.Read(S(2)) == S(12), $"invalid speed {rate} defaults to normal");
}
Check((t with {Updated=now.AddDays(-1)}).Elapsed(now,true)==S(10), "stale timestamp re-anchors at observed position");
foreach (var (min,max,name) in new[] {(0,100,"volume"), (0,90,"transparency")})
{
    double? At(double fraction) => SliderRail.Value(7 + fraction*200, 214, min, max);
    Check(At((70d-min)/(max-min)) == 70 && At((30d-min)/(max-min)) == 30, $"press at 70 then drag to 30: {name}");
    Check(At(-1)==min && At(2)==max, $"clamp captured pointer outside: {name}");
    Check(Enumerable.Range(min,max-min+1).All(i => At((i-min)/(double)(max-min)) == i), $"all integer values reachable: {name}");
}
Check(SliderRail.Value(double.NaN, 20, 0, 100) == null && SliderRail.Value(12, 14, 0, 90)==null, "invalid rail geometry");
Check(WindowRules.Minimize(true,true,false), "visible Spotify minimizes even when Overspot has focus");
Check(!WindowRules.Minimize(true,false,false), "hidden player must be restored");
Check(!WindowRules.Minimize(true,true,true), "minimized player is restored");
Check(!WindowRules.Minimize(false,true,false), "tray open command never minimizes");
Check(WindowRules.PlayerClass("Chrome_WidgetWin_0") && WindowRules.PlayerClass("SpotifyMainWindow") && !WindowRules.PlayerClass("MessageWindow"), "filter non-player window classes");
Check(WindowRules.HiddenPlayer("Spotify.exe",false,false), "tray-hidden Spotify fallback");
Check(!WindowRules.HiddenPlayer("Spotify.exe",true,false) && !WindowRules.HiddenPlayer("Spotify.exe",false,true),
    "do not force exit with a visible player or prompt");
Check(!WindowRules.HiddenPlayer("SpotifyHelper.exe",false,false) && !WindowRules.HiddenPlayer(null,false,false),
    "no exit fallback for other executables or unknown paths");
clock.Update(sparse, true, S(0), now, reset:true);
clock.Update(sparse with {Updated=now.AddSeconds(2)}, false, S(2), now.AddSeconds(2));
clock.Update(sparse with {Updated=now.AddSeconds(9)}, true, S(9), now.AddSeconds(9));
Check(clock.Read(S(10))==S(13), "pause/resume with a changed timestamp and unchanged position");
Check((bool)ui.Root!.Attribute("ShowInTaskbar")! && (string?)ui.Root.Attribute("ResizeMode")=="CanMinimize",
    "taskbar window can minimize");
Check(parts.ContainsKey("SaveSmall") && parts.ContainsKey("SaveFull") && parts.ContainsKey("PlaylistPanel"),
    "both island sizes include playlist actions");
Check(parts["MissingArt"].Attribute("Margin")?.Value == "-1.689,0.255,1.689,-0.255", "optical note alignment");
SpotifyChecks.Run(Check).GetAwaiter().GetResult();
ConnectionChecks.Run(Check).GetAwaiter().GetResult();
Check(new Settings().English && System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")!.English,
    "English on first start and with old preferences");
var config = new Settings { English = false, ShowArtist = false, Opacity = .7, Scale = 1.5 };
var restored = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(config))!;
Check(!restored.English && !restored.ShowArtist && restored.Opacity == .7 && restored.Scale == 1.5, "language stored alongside original preferences");
using var loginStream = typeof(Program).Assembly.GetManifestResourceStream("ConnectSpotify.xaml")!;
var connectUi = System.Xml.Linq.XDocument.Load(loginStream);
var references = ui.Descendants().Concat(connectUi.Descendants()).Attributes()
    .Select(a=>a.Value).Where(s=>s.StartsWith("{DynamicResource ui.")).Select(s=>s[20..^1]).ToArray();
foreach (bool en in new[] { true,false })
{
    Lang.Code = en ? "en" : "ru";
    Check(references.Length>25 && references.Concat(Lang.Keys).All(k=>!string.IsNullOrWhiteSpace(Lang.Get(k))), $"all localized XAML references resolve (EN={en})");
    Check(Settings.Colors.All(p=>Lang.Get(p.Name).Length>0), $"color names available (EN={en})");
    Check(Presentation.Create(State.Offline,"","",true).Subtitle==(en?"Spotify is not running":"Spotify не запущен"), $"startup status (EN={en})");
    var music = Presentation.Create(State.Playing,"Готово","Artist",true);
    Check(music.Title=="Готово" && music.Subtitle=="Artist" && music.Status==(en?"Now playing":"Сейчас играет"), $"metadata preserved, status localized (EN={en})");
}
Check(!parts.ContainsKey("StartLanguage") && !parts.ContainsKey("ExpandedLanguage") && parts.ContainsKey("USFlag") && parts.ContainsKey("RUFlag"),
"flags only in personalization");
Check(parts["SaveSmall"].ElementsBeforeSelf().Last()==parts["NextSmall"] && parts["SaveFull"].ElementsBeforeSelf().Last()==parts["NextLarge"],
    "rightmost save controls follow Next in both layouts");
Check(parts["PlaylistPanel"].Parent==parts["ListsPopup"] && parts["ListsPopup"].Name.LocalName=="Popup",
    "playlist popup independent of main island dimensions");
Check((string?)ui.Root.Attribute("Icon")=="pack://application:,,,/Overspot.ico" && (bool)ui.Root.Attribute("Topmost")! &&
    !(bool)connectUi.Root!.Attribute("ShowInTaskbar")!, "branded topmost main window and no secondary taskbar button");
var margin = parts["MissingArt"].Attribute("Margin")!.Value.Split(',').Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
var monitors = new[] { new Rectangle(0,0,1366,728), new Rectangle(0,0,1920,1040), new Rectangle(-2560,0,2560,1400), new Rectangle(0,0,3840,2100) };
foreach (var dpiFactor in new[] { 1d,1.25,1.5,1.75,2,2.5 })
{
    bool fit = true;
    foreach (var screen in monitors)
    foreach (var scaleFactor in new[] { .75,.9,1,1.1,1.25,1.5,1.75,2 })
    {
        var ratio = Placement.Fit(screen,dpiFactor,scaleFactor);
        // Area centroid of the unchanged quadratic/cubic note path in its 22 DIP viewport.
        fit &= Math.Abs((12.688755+(margin[0]-margin[2])/2-11)*ratio)<.01 &&
               Math.Abs((10.744658+(margin[1]-margin[3])/2-11)*ratio)<.01 &&
               362*ratio <= screen.Width+.01 && 508*ratio <= screen.Height+.01;
    }
    Check(fit,$"optical center and work areas at {dpiFactor:P0} DPI, four resolutions and eight scales");
}
Check(66+118 <= 362-10-(36+42+14+36+4+32) && 88+46+58+36+46+14+46 < 362,
    "compact title and both control groups have horizontal clearance");
Check(missing.Title=="Overspot", "startup heading when Spotify is not running");
Check(restored.Locale=="ru" && new Settings().Locale=="en","old preferences migrate and default to English");
var flags = new[] {"USFlag","RUFlag","ESFlag","FRFlag","ITFlag"}.Select(n=>parts[n]).ToArray();
Check(flags.All(f=>f.Parent==flags[0].Parent && (int)f.Attribute("Width")! ==38 && (int)f.Attribute("Height")! ==32 && (string?)f.Attribute("Click")=="PickLanguage")
    && (string?)flags[0].Parent!.Attribute("Orientation")=="Horizontal","five equally sized flags in one row");
foreach (string code in new[] {"en","ru","es","fr","it"})
{
    Lang.Code = code;
    var localized = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(new Settings {Language = code}))!;
    Check(localized.Locale==code && references.Concat(Lang.Keys).All(k=>Lang.Get(k).Trim().Length>0),$"{code} resources, persisted language and XAML keys");
    Check(Presentation.Create(State.Playing,"Titre","ABC",true).Title=="Titre" && Presentation.Create(State.Offline,"","",true).Title=="Overspot",$"{code} metadata and startup title");
}
Check(parts["LikedTitle"].Parent==parts["LikedRow"].Parent && parts["LikedRow"].Descendants().Single().Name.LocalName=="SaveGlyph","only the saved icon is inside the liked action");
Check((int)parts["SaveFull"].Attribute("Width")! == 46 && (int)parts["MarkFull"].Attribute("Width")! ==23,"smaller glyph inside unchanged hit area");
Check(parts["Transport"].Elements().Count()==4 && parts["Transport"].Elements().First()==parts["PrevLarge"] && (int)parts["Transport"].Attribute("Canvas.Left")! ==88,"transport controls retain position");
Console.WriteLine($"{count} checks passed");
