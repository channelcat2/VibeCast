using System.Runtime.InteropServices; using System.Text; using Windows.Media.Control; using Windows.Storage.Streams;
var m = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
foreach (var s in m.GetSessions().Where(s => s.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase))) {
  var p = await s.TryGetMediaPropertiesAsync(); var i = s.GetPlaybackInfo(); var t = s.GetTimelineProperties();
  Console.WriteLine($"title {p.Title.Length>0} artist {p.Artist.Length>0} album {p.AlbumTitle.Length>0} albumartist {p.AlbumArtist.Length>0} track {p.TrackNumber}/{p.AlbumTrackCount} genres [{string.Join("|",p.Genres)}] type {p.PlaybackType}");
  Console.WriteLine($"{i.PlaybackStatus} shuffle {i.IsShuffleActive} repeat {i.AutoRepeatMode} rate {i.PlaybackRate} pos {t.Position} of {t.EndTime} at {t.LastUpdatedTime}");
  if (p.Thumbnail != null) { using var r = await p.Thumbnail.OpenReadAsync(); var b = new byte[r.Size]; var d = new DataReader(r); await d.LoadAsync((uint)r.Size); d.ReadBytes(b); 
    var dec = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(r); Console.WriteLine($"cover {r.ContentType} {b.Length} bytes {dec.PixelWidth}x{dec.PixelHeight}"); } else Console.WriteLine("no cover");
}
var ids = System.Diagnostics.Process.GetProcessesByName("Spotify").Select(p => (uint)p.Id).ToHashSet();
W.EnumWindows((h, _) => { W.GetWindowThreadProcessId(h, out var id); if (ids.Contains(id)) { var c = new StringBuilder(200); W.GetClassName(h, c, 200); W.GetWindowRect(h, out var r); W.DwmGetWindowAttribute(h, 14, out var cl, 4); Console.WriteLine($"window {h:x} pid {id} {c} visible {W.IsWindowVisible(h)} iconic {W.IsIconic(h)} cloaked {cl} rect {r.l},{r.t},{r.r},{r.b}"); } return true; }, 0);
var f = W.GetForegroundWindow(); W.GetWindowThreadProcessId(f, out var fp); Console.WriteLine("Spotify in front: " + ids.Contains(fp));
static class W {
 public delegate bool E(nint h, nint l); public struct R { public int l,t,r,b; }
 [DllImport("user32")] public static extern bool EnumWindows(E e, nint l);
 [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint h, out uint p);
 [DllImport("user32", CharSet=CharSet.Unicode)] public static extern int GetClassName(nint h, StringBuilder s, int n);
 [DllImport("user32")] public static extern bool IsWindowVisible(nint h);
 [DllImport("user32")] public static extern bool IsIconic(nint h);
 [DllImport("user32")] public static extern bool GetWindowRect(nint h, out R r);
 [DllImport("user32")] public static extern nint GetForegroundWindow();
 [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint h, int a, out int v, int s);
}
