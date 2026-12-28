using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>How one app looks on the home page. Plex has no <see cref="WebApp"/>.</summary>
internal sealed record AppLook(WebApp? App, string Name, string Tagline, Color Deep, Color Bright, Color Second, (string Path, double Opacity)[] Marks) : Look(Name, Tagline, Deep, Bright, Second, Marks)
{
    public static readonly AppLook[] All =
    [
        new(null, "Plex", "Your own films and series", C(0x5A3200), C(0xE5A00D), C(0x8A2F6B),
            [("M11.643 0H4.68l7.679 12L4.68 24h6.963l7.677-12-7.677-12", 1)]),
        new(Web("youtube"), "YouTube", "Videos, music and live", C(0x6E0016), C(0xFF1F3D), C(0xB0208A),
            [("M23.498 6.186a3.016 3.016 0 0 0-2.122-2.136C19.505 3.545 12 3.545 12 3.545s-7.505 0-9.377.505A3.017 3.017 0 0 0 .502 6.186C0 8.07 0 12 0 12s0 3.93.502 5.814a3.016 3.016 0 0 0 2.122 2.136c1.871.505 9.376.505 9.376.505s7.505 0 9.377-.505a3.015 3.015 0 0 0 2.122-2.136C24 15.93 24 12 24 12s0-3.93-.502-5.814zM9.545 15.568V8.432L15.818 12l-6.273 3.568z", 1)]),
        new(Web("netflix"), "Netflix", "Films and series", C(0x2A0206), C(0xB8070F), C(0x3B1C8C),
            [("M13.887 0v24h4.715V0zM5.398 0v24h4.715V0z", 0.62), ("M5.398 0l8.348 23.602c2.346.059 4.856.398 4.856.398L10.113 0z", 1)]),
        new(Web("crunchyroll"), "Crunchyroll", "Anime, new and old", C(0x7A2A00), C(0xFF7A1A), C(0xC2275A),
            [("M2.933 13.467a10.55 10.55 0 1 1 21.067-.8V12c0-6.627-5.373-12-12-12S0 5.373 0 12s5.373 12 12 12h.8a10.617 10.617 0 0 1-9.867-10.533zM19.2 14a3.85 3.85 0 0 1-3.867-3.867c0-1.6 1.067-3.067 2.533-3.6a8.3 8.3 0 0 0-3.2-.667A8.267 8.267 0 0 0 6.4 14.133a8.267 8.267 0 0 0 8.267 8.267 8.267 8.267 0 0 0 8.266-8.267c0-.533 0-1.066-.133-1.6A3.86 3.86 0 0 1 19.2 14z", 1)]),
        new(Web("twitch"), "Twitch", "Live streams", C(0x2E1065), C(0x9146FF), C(0x1F5FD0),
            [("M11.571 4.714h1.715v5.143H11.57zm4.715 0H18v5.143h-1.714zM6 0L1.714 4.286v15.428h5.143V24l4.286-4.286h3.428L22.286 12V0zm14.571 11.143l-3.428 3.428h-3.429l-3 3v-3H6.857V1.714h13.714Z", 1)]),
        new(Web("disney"), "Disney+", "Disney, Pixar, Marvel, Star Wars", C(0x04103A), C(0x1A4DD8), C(0x0E8C9E),
            [("M1.6 17.6A11.4 9.4 0 0 1 22.4 11l-1.3 1A9.9 8 0 0 0 3.1 18.5z", 0.7), ("M13.5 8.4h2.4v3.4h3.4v2.4h-3.4v3.4h-2.4v-3.4h-3.4v-2.4h3.4z", 1)]),
        new(Web("hulu"), "Hulu", "Series, films and live TV", C(0x03331C), C(0x1CBE6A), C(0x0F6E7A),
            [("M14.707 15.957h1.912V8.043h-1.912zm-3.357-2.256a.517.517 0 01-.512.511H9.727a.517.517 0 01-.512-.511v-3.19H7.303v3.345c0 1.368.879 2.09 2.168 2.09h1.868c1.189 0 1.912-.856 1.912-2.09V10.51h-1.912c.01 0 .01 3.09.01 3.19zm10.75-3.19v3.19a.517.517 0 01-.512.511h-1.112a.517.517 0 01-.511-.511v-3.19h-1.912v3.345c0 1.368.878 2.09 2.167 2.09h1.868c1.19 0 1.912-.856 1.912-2.09V10.51zm-18.32 0H2.557c-.434 0-.645.11-.645.11V8.044H0v7.903h1.9v-3.179c0-.278.234-.511.512-.511h1.112c.278 0 .511.233.511.511v3.19h1.912v-3.446c0-1.445-.967-2-2.167-2Z", 1)]),
        new(Web("max"), "HBO Max", "HBO, Warner Bros. and more", C(0x10063A), C(0x5B2BE0), C(0x1B2C8F),
            [("M3.784 8.716c-.655 0-1.32.29-2.173.946v-.78H0v6.236h1.715V11.24c.749-.592 1.091-.78 1.372-.78.333 0 .551.209.551.729v3.928h1.715V11.23c.748-.582 1.081-.769 1.372-.769.333 0 .55.208.55.728v3.928H8.99v-4.53c0-1.403-.8-1.871-1.57-1.871-.654 0-1.32.27-2.192.936-.28-.697-.894-.936-1.444-.936zm8.689 0c-1.705 0-3.118 1.466-3.118 3.284 0 1.82 1.413 3.285 3.118 3.285.842 0 1.57-.312 2.131-.988v.82h1.632V8.883h-1.632v.822c-.561-.676-1.29-.988-2.131-.988zm4.064.166c.707 1.102 1.507 2.09 2.443 3.077a26.593 26.593 0 0 0-2.443 3.16h2.069a13.603 13.603 0 0 1 1.673-2.183 14.067 14.067 0 0 1 1.632 2.182H24a25.142 25.142 0 0 0-2.432-3.16A23.918 23.918 0 0 0 24 8.883h-2.047a14.65 14.65 0 0 1-1.674 2.11 13.357 13.357 0 0 1-1.674-2.11zm-3.804 1.279c1.018 0 1.84.82 1.84 1.84a1.837 1.837 0 0 1-1.84 1.839c-1.019 0-1.84-.82-1.84-1.84 0-1.018.821-1.84 1.84-1.84zm0 .415c-.78 0-1.414.633-1.414 1.423s.634 1.424 1.413 1.424c.78 0 1.414-.634 1.414-1.424s-.634-1.424-1.414-1.424z", 1)]),
        new(Web("prime"), "Prime Video", "Amazon Originals and more", C(0x00203A), C(0x1A98FF), C(0x0B4FA3),
            [("M0 9.508c0-.043.01-.073.028-.09.018-.017.047-.025.086-.025h.329c.07 0 .112.034.127.101l.032.119c.091-.088.202-.159.33-.21a1.04 1.04 0 0 1 .396-.079c.294 0 .528.109.7.326.171.217.257.51.257.88 0 .254-.042.475-.127.665-.086.19-.201.335-.347.437a.85.85 0 0 1-.502.154c-.125 0-.243-.02-.355-.06a.857.857 0 0 1-.288-.164v1.003c0 .043-.008.073-.025.09-.017.016-.046.025-.09.025H.115c-.04 0-.068-.009-.086-.025-.019-.017-.028-.047-.028-.09zm1.113.32a.868.868 0 0 0-.447.124v1.206a.834.834 0 0 0 .447.124c.17 0 .296-.058.376-.174.081-.117.121-.3.121-.55 0-.254-.04-.439-.118-.555-.08-.116-.206-.174-.379-.174zm2.248-.087c.121-.134.236-.23.344-.286a.733.733 0 0 1 .345-.085h.063c.043 0 .073.009.092.025.018.017.027.047.027.09v.385c0 .04-.008.068-.025.087-.017.018-.046.027-.089.027a.923.923 0 0 1-.082-.004 1.369 1.369 0 0 0-.383.025c-.1.02-.186.045-.256.076v1.54c0 .04-.008.069-.025.087-.016.018-.046.028-.089.028h-.437c-.04 0-.069-.01-.087-.028-.018-.018-.028-.047-.028-.087V9.508c0-.043.01-.073.028-.09.018-.017.047-.025.087-.025h.328c.07 0 .112.034.128.1zm1.526-.71a.396.396 0 0 1-.278-.096.338.338 0 0 1-.105-.262c0-.11.035-.197.105-.26a.395.395 0 0 1 .278-.097c.116 0 .208.032.278.096.07.064.105.151.105.261a.34.34 0 0 1-.105.262.396.396 0 0 1-.278.096zm-.333.477c0-.043.01-.073.027-.09.019-.017.048-.025.087-.025h.438c.043 0 .072.008.089.025s.025.047.025.09v2.113c0 .04-.008.069-.025.087-.017.018-.046.028-.09.028h-.437c-.04 0-.068-.01-.087-.028-.018-.018-.027-.047-.027-.087zm1.837.11c.161-.107.306-.183.435-.227.13-.045.263-.067.4-.067.273 0 .466.098.579.294.155-.104.3-.18.438-.225.137-.046.278-.069.424-.069.213 0 .377.06.495.179.117.12.175.286.175.5v1.618c0 .04-.008.069-.025.087-.017.019-.046.027-.089.027h-.438c-.04 0-.068-.008-.086-.027-.018-.018-.028-.047-.028-.087V10.15c0-.208-.092-.312-.278-.312-.164 0-.33.04-.497.119v1.664c0 .04-.008.069-.025.087-.017.019-.046.027-.09.027h-.437c-.04 0-.068-.008-.086-.027-.019-.018-.028-.047-.028-.087V10.15c0-.208-.093-.312-.278-.312-.17 0-.337.04-.502.123v1.66c0 .04-.008.069-.025.087-.017.019-.046.027-.089.027h-.438c-.039 0-.068-.008-.086-.027-.018-.018-.027-.047-.027-.087V9.508c0-.043.009-.073.027-.09.018-.017.047-.025.086-.025h.329c.07 0 .112.034.128.101zm4.387 1.16a1.81 1.81 0 0 1-.451-.05c.018.204.08.35.185.44.105.088.263.132.476.132.085 0 .168-.005.249-.016a3.08 3.08 0 0 0 .362-.078.143.143 0 0 1 .023-.002c.052 0 .078.035.078.105v.211c0 .049-.007.083-.02.103a.169.169 0 0 1-.08.053 1.953 1.953 0 0 1-.708.128c-.377 0-.666-.103-.868-.312-.203-.207-.304-.505-.304-.893 0-.398.104-.71.31-.935.207-.227.494-.34.862-.34.283 0 .504.069.664.206a.69.69 0 0 1 .24.55c0 .23-.087.403-.258.52-.172.119-.425.177-.76.177zm.064-.99c-.292 0-.46.18-.506.54.122.025.257.037.406.037.155 0 .267-.024.337-.071.07-.047.105-.12.105-.218 0-.193-.114-.289-.342-.289zm2.948 1.946a.21.21 0 0 1-.075-.011.119.119 0 0 1-.05-.037.274.274 0 0 1-.038-.071l-.777-2.04a1.863 1.863 0 0 1-.023-.063.162.162 0 0 1-.009-.05c0-.047.03-.07.091-.07h.454c.049 0 .084.01.107.028.023.018.04.049.052.092l.468 1.622.477-1.622a.175.175 0 0 1 .052-.092c.023-.018.058-.027.107-.027h.44c.061 0 .091.022.091.068a.16.16 0 0 1-.009.05l-.022.065-.777 2.039a.274.274 0 0 1-.039.07.122.122 0 0 1-.047.038.207.207 0 0 1-.078.01zm2.02-2.703a.393.393 0 0 1-.277-.097.338.338 0 0 1-.105-.26c0-.11.035-.198.105-.262a.393.393 0 0 1 .277-.096c.115 0 .207.032.277.096.07.064.104.151.104.261 0 .11-.034.197-.104.261a.393.393 0 0 1-.277.097zm-.218 2.703c-.04 0-.068-.01-.086-.028-.019-.018-.028-.047-.028-.087V9.507c0-.043.01-.072.028-.09.018-.016.047-.024.086-.024h.436c.042 0 .072.008.089.025.016.017.024.046.024.09v2.111c0 .04-.008.07-.024.087-.017.019-.047.028-.09.028zm1.948.05a.869.869 0 0 1-.513-.153.97.97 0 0 1-.334-.426 1.6 1.6 0 0 1-.116-.63c0-.38.09-.682.268-.91a.856.856 0 0 1 .709-.341.98.98 0 0 1 .622.206V8.458c0-.043.01-.073.027-.09.018-.016.047-.025.087-.025h.436c.042 0 .071.009.088.025.017.017.025.047.025.09v3.161c0 .04-.008.07-.025.087-.017.019-.046.028-.088.028h-.364a.135.135 0 0 1-.084-.023.137.137 0 0 1-.043-.078l-.027-.105a.958.958 0 0 1-.668.256zm.218-.504a.762.762 0 0 0 .418-.128v-1.21a.872.872 0 0 0-.45-.114c-.16 0-.28.06-.358.18-.08.121-.118.304-.118.548 0 .245.041.426.124.546.084.119.212.178.384.178zm2.588-.51c-.169 0-.315-.016-.44-.05.018.201.078.345.18.432.103.087.257.13.465.13.083 0 .164-.005.242-.016a2.997 2.997 0 0 0 .354-.076.135.135 0 0 1 .022-.002c.05 0 .075.035.075.103v.207c0 .048-.007.082-.02.101a.165.165 0 0 1-.077.052 1.895 1.895 0 0 1-.69.126c-.367 0-.65-.102-.846-.306-.197-.204-.296-.496-.296-.876 0-.39.1-.695.302-.917.202-.222.482-.333.84-.333.276 0 .492.068.647.203a.678.678 0 0 1 .234.539c0 .225-.084.395-.251.51-.168.115-.415.173-.74.173zm.063-.97c-.285 0-.45.176-.494.53.119.024.25.036.396.036.15 0 .26-.024.329-.07.068-.046.102-.117.102-.213 0-.19-.111-.284-.333-.284zm2.442 2.003c-.36 0-.642-.11-.845-.328-.203-.218-.304-.523-.304-.914 0-.388.101-.691.304-.91.203-.218.485-.327.845-.327s.642.109.845.327c.203.219.304.522.304.91 0 .39-.101.696-.304.914-.203.218-.485.328-.845.328zm0-.514c.318 0 .477-.242.477-.728 0-.483-.16-.724-.477-.724-.318 0-.477.241-.477.724 0 .486.16.728.477.728zm-6.844 1.886c.405-.306.944-.408 1.39-.408.418 0 .756.09.828.185.15.2-.039 1.584-.775 2.244-.112.102-.22.047-.17-.087.166-.442.536-1.436.36-1.677-.175-.242-1.158-.115-1.6-.058-.068.008-.107-.02-.112-.061v-.023c.004-.036.03-.078.079-.115zm-10.184-.172a.105.105 0 0 1 .106-.091c.027 0 .057.009.089.028a11.778 11.778 0 0 0 6.194 1.772c1.52 0 3.19-.34 4.726-1.043.232-.105.426.164.2.346-1.371 1.09-3.359 1.67-5.07 1.67-2.397 0-4.557-.956-6.191-2.547a.173.173 0 0 1-.054-.097Z", 1)]),
        new(Web("appletv"), "Apple TV", "Apple Originals, F1 and MLS", C(0x0B0B0F), C(0x5C5C66), C(0x24304F),
            [("M20.57 17.735h-1.815l-3.34-9.203h1.633l2.02 5.987c.075.231.273.9.586 2.012l.297-.997.33-1.006 2.094-6.004H24zm-5.344-.066a5.76 5.76 0 0 1-1.55.207c-1.23 0-1.84-.693-1.84-2.087V9.646h-1.063V8.532h1.121V7.081l1.476-.602v2.062h1.707v1.113H13.38v5.805c0 .446.074.75.214.932.14.182.396.264.75.264.207 0 .495-.041.883-.115zm-7.29-5.343c.017 1.764 1.55 2.358 1.567 2.366-.017.042-.248.842-.808 1.658-.487.71-.99 1.418-1.79 1.435-.783.016-1.03-.462-1.93-.462-.89 0-1.17.445-1.913.478-.758.025-1.344-.775-1.838-1.484-.998-1.451-1.765-4.098-.734-5.88.51-.89 1.426-1.451 2.416-1.46.75-.016 1.468.512 1.93.512.461 0 1.327-.627 2.234-.536.38.016 1.452.157 2.136 1.154-.058.033-1.278.743-1.27 2.219M6.468 7.988c.404-.495.685-1.18.61-1.864-.585.025-1.294.388-1.723.883-.38.437-.71 1.138-.619 1.806.652.05 1.328-.338 1.732-.825Z", 1)]),
        new(Web("instagram"), "Instagram", "Reels", C(0x3A0A4E), C(0xE1306C), C(0xF58529),
            [("M12 0C8.74 0 8.333.015 7.053.072 5.775.132 4.905.333 4.14.63c-.789.306-1.459.717-2.126 1.384S.935 3.35.63 4.14C.333 4.905.131 5.775.072 7.053.012 8.333 0 8.74 0 12s.015 3.667.072 4.947c.06 1.277.261 2.148.558 2.913.306.788.717 1.459 1.384 2.126.667.666 1.336 1.079 2.126 1.384.766.296 1.636.499 2.913.558C8.333 23.988 8.74 24 12 24s3.667-.015 4.947-.072c1.277-.06 2.148-.262 2.913-.558.788-.306 1.459-.718 2.126-1.384.666-.667 1.079-1.335 1.384-2.126.296-.765.499-1.636.558-2.913.06-1.28.072-1.687.072-4.947s-.015-3.667-.072-4.947c-.06-1.277-.262-2.149-.558-2.913-.306-.789-.718-1.459-1.384-2.126C21.319 1.347 20.651.935 19.86.63c-.765-.297-1.636-.499-2.913-.558C15.667.012 15.26 0 12 0zm0 2.16c3.203 0 3.585.016 4.85.071 1.17.055 1.805.249 2.227.415.562.217.96.477 1.382.896.419.42.679.819.896 1.381.164.422.36 1.057.413 2.227.057 1.266.07 1.646.07 4.85s-.015 3.585-.074 4.85c-.061 1.17-.256 1.805-.421 2.227-.224.562-.479.96-.899 1.382-.419.419-.824.679-1.38.896-.42.164-1.065.36-2.235.413-1.274.057-1.649.07-4.859.07-3.211 0-3.586-.015-4.859-.074-1.171-.061-1.816-.256-2.236-.421-.569-.224-.96-.479-1.379-.899-.421-.419-.69-.824-.9-1.38-.165-.42-.359-1.065-.42-2.235-.045-1.26-.061-1.649-.061-4.844 0-3.196.016-3.586.061-4.861.061-1.17.255-1.814.42-2.234.21-.57.479-.96.9-1.381.419-.419.81-.689 1.379-.898.42-.166 1.051-.361 2.221-.421 1.275-.045 1.65-.06 4.859-.06l.045.03zm0 3.678c-3.405 0-6.162 2.76-6.162 6.162 0 3.405 2.76 6.162 6.162 6.162 3.405 0 6.162-2.76 6.162-6.162 0-3.405-2.76-6.162-6.162-6.162zM12 16c-2.21 0-4-1.79-4-4s1.79-4 4-4 4 1.79 4 4-1.79 4-4 4zm7.846-10.405c0 .795-.646 1.44-1.44 1.44-.795 0-1.44-.646-1.44-1.44 0-.794.646-1.439 1.44-1.439.793-.001 1.44.645 1.44 1.439z", 1)]),
    ];

    private static WebApp Web(string id) => WebApp.All.First(a => a.Id == id);
    private static Color C(uint rgb) => Rgb(rgb);
}

/// <summary>
/// The home page: the apps, and what to go on watching. Everything that moves is a transform or an opacity, so it costs little
/// to draw, and the slow movement of the background stops while the page is hidden or nobody has touched the remote.
/// </summary>
public sealed partial class Launcher : Grid
{
    private const double CardWidth = 332, CardHeight = 220, CardGap = 30, PageWidth = Middle.Width, Side = 70, SplashMark = 160;
    private const double HeroTop = 112, AppsTop = 300, RowsTop = 548, AloneDrop = 130, LineStep = CardHeight + CardGap;
    private static readonly TimeSpan ChooseAgain = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(1);
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut },
        Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }, Swing = new SineEase { EasingMode = EasingMode.EaseInOut };

    private enum Area { Top, Apps, Rows }

    /// <summary>Between the colours for text and for details: words that lie over a picture.</summary>
    private static readonly Brush Soft = Frozen(0xFFCDD2DA), Glassy = Frozen(0x24FFFFFF);
    private static Brush Frozen(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    private readonly IShell _shell;
    private readonly Action<WebApp?> _open;
    private readonly Action<PluginApp> _openPlugin;
    /// <summary>The apps, and under them those for games when they have a row of their own.</summary>
    private readonly Line[] _lines = [new(0), new(1)];
    /// <summary>What shows, line after line. The second line begins at <see cref="_split"/>.</summary>
    private readonly List<Card> _cards = [];
    private int _split;
    private readonly Grid _stage = new() { RenderTransformOrigin = new Point(0.5, 0.5) }, _content = new(), _page = new(), _middle = new(), _top = new();
    private readonly Canvas _glow = new();
    private readonly List<(RadialGradientBrush Brush, byte Alpha)> _blobs = [];
    private readonly List<(TranslateTransform Move, DependencyProperty Property, double By, double Seconds)> _drift = [];
    private readonly System.Diagnostics.Stopwatch _drifted = new();
    private readonly TranslateTransform _parallax = new(), _middleMove = new(0, AloneDrop), _heroMove = new(), _pageMove = new();
    private readonly ScaleTransform _depth = new();
    private readonly Rectangle _heroShade = new() { Width = 1500, Height = 760, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly Rectangle _sheetShade = new() { Fill = Theming.Ground, Opacity = 0, IsHitTestVisible = false };
    private readonly Image[] _art = [NewArt(), NewArt()];
    private readonly TextBlock _title = Ui.Label("", 72, bold: true, maxWidth: 1600), _subtitle = Ui.Label("", 28, Soft, maxWidth: 1600);
    private readonly TextBlock _clock = Ui.Label("", 34, bold: true), _date = Ui.Label("", 22, Soft);
    private readonly StackPanel _hero;
    private readonly Viewbox _logo = Ui.Logo(50).Margin(-8, 0, 10, 0);
    public bool ShowsLogo { set => _logo.Opacity = value ? 1 : 0; }
    /// <summary>Where the mark sits on the page, for the one that flies in to join it.</summary>
    public (Point Centre, double Size) LogoOn(Visual layer) { UpdateLayout(); return (_logo.TransformToVisual(layer).Transform(new Point(25, 25)), 50); }
    private readonly Grid _heroFade = new();
    private readonly ChipRow _topChips = new();
    private readonly Canvas _rowBox = new(); // Lets the rows run past the bottom of the screen.
    private readonly Grid _splash = new() { Visibility = Visibility.Collapsed }, _sheetBox = new() { Visibility = Visibility.Collapsed }, _sheetPage = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private TileBoard? _board;
    private readonly RingLight _rowLight = new(((SolidColorBrush)Ui.Accent).Color, Color.FromRgb(0xFF, 0xF0, 0xC4));
    private List<PlexItem> _plexResume = [], _resume = [], _recommended = [];
    private readonly WebShelf _shelf;
    private readonly DiscoverFeed _discover;
    private List<string?> _rowTitles = [];
    private double _seen;
    private bool _topHidden;
    private readonly Action<WebPlace> _openWeb;
    private DateTime _chosen;
    private Screen? _sheet;
    private Area _area = Area.Apps;
    private int _index, _artFront, _artTurn, _loadTurn;
    private string? _artShown, _plexNote = "Connecting…";
    private bool _drifting, _leaving, _moved;
    private Point _mouse = new(-1, -1);
    private DateTime _touched = DateTime.UtcNow;

    /// <summary>The page is giving way to an app that has not drawn anything yet.</summary>
    public bool Covering => _splash.Visibility == Visibility.Visible && IsVisible;

    public Launcher(IShell shell, Action<WebApp?> open, WebShelf shelf, Action<WebPlace> openWeb, Action<PluginApp> openPlugin)
    {
        (_shell, _open, _shelf, _openWeb, _openPlugin) = (shell, open, shelf, openWeb, openPlugin);
        shell.Link.Changed += BuildChips;
        shelf.Changed += () => { if (_board is { } b && IsVisible && !Covering) ShowRows(b); };
        _discover = new DiscoverFeed(shell, () => IsVisible && !Covering && _sheet is null);
        _discover.Changed += () => { if (_board is { } b && IsVisible && !Covering) ShowRows(b); };
        Background = Ui.Background;
        ClipToBounds = true;

        // ---- Background: soft lights in the app's colours, artwork over them, then shade to keep the text readable ----
        _glow.RenderTransform = _parallax;
        Blob(1800, 0xE8, -0.12, -0.75, 260, 150, 23);
        Blob(1700, 0xD0, 0.62, -0.5, -300, 190, 31);
        Blob(1500, 0xA0, 0.3, 0.35, 340, -160, 27);
        Children.Add(_glow);
        foreach (var a in _art) Children.Add(a);
        var shade = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops = { new(Color.FromArgb(0x58, 14, 16, 19), 0), new(Color.FromArgb(0x30, 14, 16, 19), 0.3), new(Color.FromArgb(0xB8, 14, 16, 19), 0.62), new(Color.FromArgb(0xF2, 14, 16, 19), 1) }, // The rows lie on calm ground.
        };
        shade.Freeze();
        AddTheme(shade);
        Children.Add(new Rectangle { Fill = Grain(), IsHitTestVisible = false });

        // Darker behind the words, so that they stay readable on a bright picture.
        var behind = new RadialGradientBrush { GradientStops = { new(Color.FromArgb(0xB8, 14, 16, 19), 0), new(Color.FromArgb(0x70, 14, 16, 19), 0.5), new(Color.FromArgb(0, 14, 16, 19), 1) } };
        behind.Freeze();
        _heroShade.Fill = behind;
        _content.Children.Add(_heroShade);

        // ---- Top line ----
        _top.Margin = new Thickness(Side, 44, Side, 0);
        _top.VerticalAlignment = VerticalAlignment.Top;
        var word = new StackPanel { Orientation = Orientation.Horizontal, Children = { _logo, Ui.Label("VibeCast", 34, bold: true) } };
        var version = Ui.Label(Updates.Version, 18, Soft).Margin(12, 0, 0, 7);
        (version.VerticalAlignment, version.Opacity) = (VerticalAlignment.Bottom, 0.6);
        word.Children.Add(version);
        BuildChips();
        _topChips.Clicked += () => Focus(Area.Top, 0);
        word.VerticalAlignment = _topChips.VerticalAlignment = _date.VerticalAlignment = _clock.VerticalAlignment = VerticalAlignment.Center;
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(_topChips);
        right.Children.Add(_date.Margin(16, 2, 22, 0));
        right.Children.Add(_clock);
        _top.Children.Add(word);
        _top.Children.Add(right);

        // ---- What is highlighted, in words, above the apps ----
        (_title.TextWrapping, _title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis); // Names of videos can be long.
        _hero = Ui.Stack(_title, _subtitle.Margin(2, 6, 0, 0)).Margin(Side, HeroTop, Side, 0);
        _hero.RenderTransform = _heroMove;
        foreach (var look in AppLook.All) AddCard(look, null);
        ArrangeCards(false);
        _middle.Width = PageWidth;
        _middle.HorizontalAlignment = HorizontalAlignment.Center;
        _middle.RenderTransform = _middleMove;
        _heroFade.Children.Add(_hero);
        _middle.Children.Add(_heroFade);
        foreach (var l in _lines) _middle.Children.Add(l.Halos); // Under the cards of both lines, so that their light falls on none of them.
        foreach (var l in _lines) _middle.Children.Add(l.Cards);
        _page.Children.Add(_middle);
        _page.Children.Add(_rowBox);
        _page.RenderTransform = _pageMove;
        _content.Children.Add(_page);
        _content.Children.Add(_outsideBox);
        _content.Children.Add(_top);
        _content.Children.Add(BuildInfo());
        _content.Children.Add(BuildHint());
        _content.Opacity = 0;
        _stage.RenderTransform = _depth;
        _stage.Children.Add(_content);
        Children.Add(_stage);
        Children.Add(_sheetShade);
        (_sheetBox.RenderTransform, _sheetBox.RenderTransformOrigin) = (_sheetDepth, new Point(0.5, 0.5));
        _sheetBox.Children.Add(_sheetPage);
        Children.Add(_sheetBox);
        Children.Add(_splash);

        _going.Tick += (_, _) => { _going.Stop(); KeepStage(); };
        SizeChanged += (_, _) => { KeepStage(); PlaceColumn(); PlaceBlobs(); PlaceRow(); LoadTiles(); Paint(0); };
        _tick.Tick += (_, _) => Tick();
        Paint(0);
    }

    private void AddCard(Look look, PluginApp? plugin)
    {
        var art = plugin is null ? TileArt.Own(((AppLook)look).App?.Id ?? "plex")
            : _shell.Plugins.Running.FirstOrDefault(r => r.Apps.Contains(plugin)) is { } from ? TileArt.In(from.Folder, plugin.Id) : TileArt.Own(plugin.Id);
        var card = new Card(look, plugin, art)
        {
            Id = plugin is null ? ((AppLook)look).App?.Id ?? "plex" : $"{_shell.Plugins.Running.FirstOrDefault(r => r.Apps.Contains(plugin))?.Manifest.Id ?? "vibecast"}/{plugin.Id}",
        };
        card.MouseMove += (_, _) => { if (_moved && !_wheeled && !Moving && _cards.IndexOf(card) is var at && at >= 0 && (_area != Area.Apps || _index != at)) Focus(Area.Apps, at); };
        card.MouseLeftButtonDown += (_, e) => _press = (card, e.GetPosition(LineOf(card).Cards));
        card.MouseRightButtonUp += (_, e) => { e.Handled = true; OfferCard(card, e.GetPosition(Window.GetWindow(this) is MainWindow w ? w.Root : this)); };
        card.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_cards.IndexOf(card) is var at and >= 0) { Focus(Area.Apps, at); Open(); } };
        _all.Add(card);
        _lines[0].Take(card);
        if (_tilePixels > 0) _ = card.Load(_tilePixels);
    }

    /// <summary>Reads the pictures of the tiles as large as this screen shows them. That is done long before the opening makes way for the page.</summary>
    private void LoadTiles()
    {
        if (ActualHeight <= 0) return;
        var pixels = Math.Min(800, (int)Math.Ceiling(Card.ArtWidth * 1.1 * ((LayoutTransform as ScaleTransform)?.ScaleY ?? 1) * VisualTreeHelper.GetDpi(this).DpiScaleY / 40) * 40);
        if (pixels == _tilePixels) return;
        _tilePixels = pixels;
        foreach (var c in _cards) _ = c.Load(pixels);
    }
    private int _tilePixels;

    /// <summary>What plugins add has changed: their apps come after the others unless they were moved, and Discover asks the one that downloads.</summary>
    public void PluginsChanged(IReadOnlyList<PluginApp> plugins)
    {
        if (!_all.Where(c => c.Plugin is not null).Select(c => c.Plugin).SequenceEqual(plugins))
        {
            PutDown();
            foreach (var c in _all.Where(c => c.Plugin is not null).ToList()) { _all.Remove(c); _cards.Remove(c); LineOf(c).Drop(c); }
            foreach (var p in plugins) AddCard(p.Look, p);
            ArrangeCards(false);
            foreach (var c in _cards.Where(c => c.Plugin is not null)) if (IsVisible) c.Rise(0);
            Paint(0);
        }
        if (IsVisible && !Covering) _discover.Start();
    }

    // ---- What the title in focus is, over the rows ----

    private readonly OneRating _infoRating = new(27, 44);
    private readonly TextBlock _infoTitle = Ui.Label("", 44, bold: true), _infoMeta = Ui.Label("", 22, Ui.Dim).Margin(0, 8, 0, 0), _infoAbout = Ui.Label("", 22).Margin(0, 12, 0, 0);
    private readonly Grid _infoPage = new() { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Grid _info = new() { VerticalAlignment = VerticalAlignment.Top, Height = 330, Opacity = 0, IsHitTestVisible = false };
    private string? _infoShown;
    private int _infoTurn;

    /// <summary>Like Search: down in the rows, the top of the page says what the title in focus is, how it is rated, and what it is about.</summary>
    private Grid BuildInfo()
    {
        var page = ((SolidColorBrush)Ui.Background).Color;
        var fade = new LinearGradientBrush(Color.FromArgb(0xF4, page.R, page.G, page.B), Color.FromArgb(0, page.R, page.G, page.B), 90);
        fade.GradientStops[0].Offset = 0.62;
        fade.Freeze();
        _info.Children.Add(new Rectangle { Fill = fade });
        (_infoTitle.TextWrapping, _infoTitle.TextTrimming, _infoMeta.TextWrapping, _infoMeta.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        (_infoAbout.MaxHeight, _infoAbout.TextTrimming) = (62, TextTrimming.WordEllipsis);
        var words = Ui.Stack(RatingMarks.Beside(_infoTitle, _infoRating), _infoMeta, _infoAbout);
        (words.MaxWidth, words.Margin) = (1500, new Thickness(Side, 46, Side, 0));
        _infoPage.Children.Add(words);
        _info.Children.Add(_infoPage);
        return _info;
    }

    private async void ShowInfo(PlexItem? item, bool on)
    {
        Move(_info, OpacityProperty, on && item is not null ? 1 : 0, 220);
        if (!on || item is null || item.RatingKey == _infoShown && item.RatingKey.Length > 0) return;
        var turn = ++_infoTurn;
        _infoShown = item.RatingKey;
        _infoTitle.Text = item.Type == "episode" ? item.GrandparentTitle ?? item.Title : item.DisplayTitle;
        if (item.Web is not null || item.Door is not null) _infoMeta.Text = item.DisplaySubtitle; else _infoMeta.Text = Showcase.Meta(item);
        _infoRating.Of(item);
        _infoAbout.Text = item.Found?.Overview ?? item.Summary ?? "";
        if (item.Web is not null || item.Door is not null || item.Found is not null || item.Catalog is not null || !string.IsNullOrEmpty(item.Summary) || _shell.Server is null) return;
        await Task.Delay(150); // Running along a row asks Plex nothing.
        if (turn != _infoTurn) return;
        try
        {
            if (await _shell.Titles.Get(item.RatingKey) is { } full && turn == _infoTurn) { _infoMeta.Text = Showcase.Meta(full); _infoAbout.Text = full.Summary ?? ""; }
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }

    // ---- Coming and going ----

    /// <summary>Shows the page. The apps rise into place one after another.</summary>
    public void Enter()
    {
        PutDown();
        _leaving = false;
        _touched = _entered = DateTime.UtcNow;
        EndSplash();
        Settled();
        BeginAnimation(OpacityProperty, null);
        Opacity = _content.Opacity = 1;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Tick();
        _tick.Start();
        Move(_top, OpacityProperty, _topHidden ? 0 : 1, 500, from: 0);
        Move(_hero, OpacityProperty, 1, 450, 60, from: 0);
        for (var i = 0; i < _cards.Count; i++) _cards[i].Rise(80 + 55 * i);
        Move(_rowBox, OpacityProperty, 1, 500, 380, from: 0);
        Reload();
    }

    /// <summary>Shows the page as it was left, for a film that shrinks back into it.</summary>
    public void Return()
    {
        _leaving = false;
        _touched = _entered = DateTime.UtcNow;
        EndSplash();
        Settled();
        BeginAnimation(OpacityProperty, null);
        Opacity = _content.Opacity = 1;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Tick();
        _tick.Start();
    }

    // ---- Back from an app ----

    /// <summary>
    /// Gets the page ready for an app that shrinks back into it, unseen: everything is in its place, and the app has the focus. Says where the app belongs,
    /// in units of the window, and how round that is. Null when it has no place in sight, such as an app that is hidden here.
    /// </summary>
    /// <param name="covered">A picture of the page lies over it until <see cref="Landed"/>. So it is in its place at once, and only has to be drawn.</param>
    public HomePlace? Await(WebApp? web, PluginApp? plugin, bool covered = false)
    {
        if (covered) _theme.Held = true;
        var place = Ready(web, plugin, covered);
        if (_sheet is not null) { _theme.Held = false; return null; }
        _coming = true;
        Uncover(); // Its shades may be gone, if somebody was on the way back from the arcade.
        return place;
    }

    /// <summary>There is no picture over it after all.</summary>
    public void Uncovered()
    {
        _theme.Held = false;
        if (_sheet is not null) return;
        FocusLeft();
        // As it looks when the movement begins, for it may be seen a moment before that.
        AsOne(true);
        (_depth.ScaleX, _depth.ScaleY, _sheetShade.Opacity) = (Far, Far, Dusk);
    }

    /// <summary>All of it can be seen as soon as it is drawn. A theme that has begun anew is missing at first.</summary>
    public bool Whole => !_theme.Fresh;

    /// <summary>A theme moves behind the page, with nothing of the page's own over it.</summary>
    public bool Themed => _themed && _themeRuns && _sheet is null;
    /// <summary>It stands still on purpose just now.</summary>
    public bool ThemeHolds => _theme.Holds;

    /// <summary>Something is about to move over it.</summary>
    public void Hold() => _theme.Held = true;

    /// <summary>The movement over it has ended. Done when all of it can be seen, a theme too.</summary>
    public Task Landed()
    {
        var shown = _theme.Held ? _theme.Release() : Task.CompletedTask;
        if (_sheet is null) Settled();
        RunTheme();
        return shown;
    }

    /// <summary>Nothing lies over it any more, so the focus goes to the app that was left, unless somebody has moved it.</summary>
    public void FocusLeft()
    {
        if (_left is not { } l) return;
        _left = null;
        if (IsVisible && _sheet is null && _area == Area.Apps && _index == l.From && l.To < _cards.Count) Focus(Area.Apps, l.To);
    }
    private (int From, int To)? _left; // See FocusLeft.
    private const double Dusk = 0.5;
    private bool _coming; // The page is still on its way, and its rows keep still.

    /// <summary>Where a film of Plex goes that has no place of its own on the page.</summary>
    public HomePlace? PlexCard => Ready(null, null);

    private HomePlace? Ready(WebApp? web, PluginApp? plugin, bool covered = false)
    {
        PutDown();
        Return();
        foreach (var c in _cards) c.Stand();
        foreach (var e in new UIElement[] { _hero, _rowBox }) { e.BeginAnimation(OpacityProperty, null); e.Opacity = 1; }
        var at = _cards.FindIndex(c => plugin is not null ? c.Plugin == plugin : c.Plugin is null && ((AppLook)c.Look).App == web);
        _left = null;
        // It was opened from the menu, or by voice. In the picture over the page the focus is where it was, so it moves on only once that is gone.
        if (_area == Area.Apps && at >= 0 && at != _index) { if (covered) _left = (_index, at); else Focus(Area.Apps, at); }
        Reload();
        UpdateLayout();
        if (_sheet is not null || Window.GetWindow(this) is not { } window) return null;
        if (_area == Area.Rows && plugin is not null && _doors.Contains(plugin))
            return _board is { Selected: { } way } rows && way.Door == plugin.Id && TitleMenus.InWindow(rows, rows.FocusArea) is { } door ? new(door, 10, rows.FocusPrint) : null;
        if (_area == Area.Rows && plugin is null && _board is { Selected: { } item } board && (item.Web is { } place ? place.App == web?.Id : web is null) && TitleMenus.InWindow(board, board.FocusArea) is { } tile) return new(tile, 10, board.FocusPrint);
        if (at < 0) return null;
        var line = LineOf(_cards[at]);
        // It was opened from elsewhere, such as by voice. Its card may still be in sight, and the focus stays where it was.
        if (_area != Area.Apps || at != _index) return !_topHidden ? new(line.Cards.TransformToAncestor(window).TransformBounds(new(Canvas.GetLeft(_cards[at]) + line.Shift - line.Slide.X, 0, CardWidth, CardHeight)), 22, _cards[at].Print) : null;
        // Where it comes to rest, for the line may still be sliding and the card growing.
        var card = new Rect(Canvas.GetLeft(_cards[at]) + line.Shift - line.Slide.X, 0, CardWidth, CardHeight);
        card.Inflate(CardWidth * (Card.Lit - 1) / 2, CardHeight * (Card.Lit - 1) / 2);
        card.Offset(0, Card.Lift);
        return new(line.Cards.TransformToAncestor(window).TransformBounds(card), 22 * Card.Lit, _cards[at].Print);
    }

    /// <summary>The page comes nearer and lights up, while what was in front of it shrinks or fades.</summary>
    public async void Arrive(int ms)
    {
        if (_sheet is not null) return; // Settings that were opened with it have a movement of their own.
        if (_returns) { FlyIn(); return; }
        var turn = _sheetTurn;
        PageGoes(ms + 100);
        Step(_depth, 1, ms, from: Far);
        Move(_sheetShade, OpacityProperty, 0, ms, from: Dusk);
        await Task.Delay(ms + 60);
        if (turn == _sheetTurn) Settled();
    }

    /// <summary>The picture in focus, when that is a film to go on watching.</summary>
    public (Rect Area, ImageSource? Image)? Picture =>
        _area == Area.Rows && _board is { Selected: { } item } && item.Web is null && _resume.Contains(item) && TitleMenus.InWindow(_board, _board.FocusArea) is { } r ? (r, _board.FocusImage) : null;

    /// <summary>Where a film that is closed goes, and what the page shows there, drawn as large as asked for.</summary>
    public (Rect Area, Func<int, int, ImageSource?> Print)? Landing => Picture is { } p ? (p.Area, _board!.FocusPrint) : null;

    /// <summary>A film was closed at this place. The row says so before the page comes back, so that nothing on it changes once it is there.</summary>
    public void Left(PlexItem film, long at)
    {
        if (_area != Area.Rows || _board is not { Selected: { } on } board || !_resume.Contains(on) || Resuming.After(_plexResume, film, at) is not { } list) return;
        _plexResume = list;
        ShowRows(board, list[0].RatingKey);
    }

    /// <summary>Hides the page at once.</summary>
    public void Hide()
    {
        _tick.Stop();
        Drift(false);
        Visibility = Visibility.Collapsed;
        EndSplash();
    }

    /// <summary>Fades to whatever is under the page.</summary>
    public async Task Dismiss()
    {
        _leaving = true;
        IsHitTestVisible = false;
        Move(this, OpacityProperty, 0, 240);
        if (_sheet is null) Step(_depth, Near, 260);
        await Task.Delay(250);
        if (_leaving) Hide();
    }

    /// <summary>
    /// The chosen card grows until it fills the screen. Its mark stays, breathing slowly, until the app has something to show:
    /// <see cref="FadeIn"/> may come at any time, also while the card still grows. Done when the movement is.
    /// </summary>
    /// <param name="fromTile">Grows the picture in focus in the rows instead, for opening that title.</param>
    public Task Cover(WebApp? app, bool fromTile = false) => _growing = Grow(_all.First(c => c.Plugin is null && ((AppLook)c.Look).App == app), fromTile);
    public Task Cover(PluginApp app) => _growing = _all.FirstOrDefault(c => c.Plugin == app) is { } card ? Grow(card, false)
        : _doors.Contains(app) ? Grow(null, _area == Area.Rows && _board?.Selected?.Door == app.Id, app.Look) : Task.CompletedTask;

    /// <param name="card">Null for an app whose card is in a row, see <see cref="Doors"/>.</param>
    private async Task Grow(Card? card, bool fromTile, Look? door = null)
    {
#if DEBUG
        (_covered, Timing) = (DateTime.UtcNow, "no picture");
#endif
        PutDown();
        var look = card?.Look ?? door!;
        var fromCard = IsVisible && !Covering && ActualWidth > 0 && (fromTile || card is not null && _cards.Contains(card));
        var tile = fromTile && fromCard && _board is { FocusArea: { IsEmpty: false } area } b && b.FocusImage is { } shown ? (Area: b.TransformToAncestor(this).TransformBounds(area), Image: shown) : ((Rect Area, ImageSource Image)?)null;
        fromCard &= card is not null || tile is not null;
        _leaving = false;
        CloseSheet();
        EndSplash();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        IsHitTestVisible = false;
        Visibility = Visibility.Visible;

        var fill = new Grid { Background = look.Fill() };
        if (tile is null) card?.Paint(fill);
        var dark = new Rectangle { Fill = Ui.Background, Opacity = 0 };
        var mark = look.Mark(SplashMark);
        Border Pane(Brush? picture) => new() { Background = Ui.Background, Child = new Rectangle { Fill = picture }, Opacity = picture is null ? 0 : 1, RenderTransformOrigin = new Point(0.5, 0.5) };
        _app = Pane(null);
        var window = new Grid();
        if (tile is { } t) window.Children.Add(Pane(new ImageBrush(t.Image) { Stretch = Stretch.UniformToFill }));
        else _splash.Children.Add(fill);
        foreach (var e in new UIElement[] { dark, mark }) (tile is null ? _splash : window).Children.Add(e);
        window.Children.Add(_app);
        _splash.Children.Add(window);
        _splash.Visibility = Visibility.Visible;
        if (fromCard)
        {
            var r = tile?.Area ?? card!.TransformToAncestor(this).TransformBounds(new Rect(0, 0, CardWidth, CardHeight));
            var m = tile is null ? card!.MarkCentre(this) : new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            // The app keeps its proportions, so the growing card is a window onto the middle of it.
            var (near, aside, edge) = (new ScaleTransform(), new TranslateTransform(), new RectangleGeometry());
            var least = Math.Max(r.Width / ActualWidth, r.Height / ActualHeight);
            foreach (Border pane in window.Children.OfType<Border>()) pane.RenderTransform = new TransformGroup { Children = { near, aside } };
            window.Clip = edge;
            Move(near, ScaleTransform.ScaleXProperty, 1, 380, from: least);
            Move(near, ScaleTransform.ScaleYProperty, 1, 380, from: least);
            Move(aside, TranslateTransform.XProperty, 0, 380, from: r.X + r.Width / 2 - ActualWidth / 2);
            Move(aside, TranslateTransform.YProperty, 0, 380, from: r.Y + r.Height / 2 - ActualHeight / 2);
            edge.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(r, new Rect(0, 0, ActualWidth, ActualHeight), TimeSpan.FromMilliseconds(380)) { EasingFunction = Out });
            var (size, slide) = (new ScaleTransform(), new TranslateTransform());
            fill.RenderTransform = new TransformGroup { Children = { size, slide } };
            Move(size, ScaleTransform.ScaleXProperty, 1, 380, from: r.Width / ActualWidth);
            Move(size, ScaleTransform.ScaleYProperty, 1, 380, from: r.Height / ActualHeight);
            Move(slide, TranslateTransform.XProperty, 0, 380, from: r.X);
            Move(slide, TranslateTransform.YProperty, 0, 380, from: r.Y);
            var (grow, go, near0) = (new ScaleTransform(), new TranslateTransform(), (card?.MarkSize ?? 60) / SplashMark);
            mark.RenderTransformOrigin = new Point(0.5, 0.5);
            mark.RenderTransform = new TransformGroup { Children = { grow, go } };
            Move(grow, ScaleTransform.ScaleXProperty, 1, 460, from: near0);
            Move(grow, ScaleTransform.ScaleYProperty, 1, 460, from: near0);
            Move(go, TranslateTransform.XProperty, 0, 460, from: m.X - ActualWidth / 2);
            Move(go, TranslateTransform.YProperty, 0, 460, from: m.Y - ActualHeight / 2);
        }
        Move(dark, OpacityProperty, tile is null ? 1 : 0.55, 420, fromCard ? 240 : 0, from: 0);
        Drift(false);
        _breathing = Endless(mark, OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(900))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Swing, BeginTime = TimeSpan.FromMilliseconds(900),
        });
        await Task.Delay(fromCard ? 470 : 60);
    }

    /// <summary>
    /// Comes after the video of another app: the picture and the name of the next one, until that one plays. The home page itself is never seen.
    /// </summary>
    /// <param name="picture">May take a while, or not come at all.</param>
    public async void Next(WebApp? app, string name, Task<ImageSource?>? picture)
    {
        var look = _all.First(c => c.Plugin is null && ((AppLook)c.Look).App == app).Look;
        PutDown();
        _leaving = false;
        CloseSheet();
        EndSplash();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        IsHitTestVisible = false;
        Visibility = Visibility.Visible;
        Drift(false);
        var size = new ScaleTransform();
        var art = new Rectangle { Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = size };
        var mark = look.Mark(SplashMark);
        var title = Ui.Label(name, 38, bold: true, maxWidth: 1300);
        (title.TextAlignment, title.HorizontalAlignment, title.VerticalAlignment, title.Margin) = (TextAlignment.Center, HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(0, SplashMark + 110, 0, 0));
        _splash.Children.Add(new Grid { Background = Ui.Background, ClipToBounds = true, Children = { art, mark, title } });
        _splash.Visibility = Visibility.Visible;
        _growing = Task.CompletedTask;
        _breathing = Endless(mark, OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(900))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Swing, BeginTime = TimeSpan.FromMilliseconds(900),
        });
        if (picture is null || await picture is not { } image || !_splash.Children.Contains((UIElement)art.Parent)) return;
        art.Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        Move(art, OpacityProperty, 0.4, 420, from: 0);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Move(size, p, 1.06, 12_000, from: 1);
    }
    private Task _growing = Task.CompletedTask;
#if DEBUG
    private DateTime _covered;
    internal string Timing { get; private set; } = "";
#endif
    private Border? _app;
    private Action? _breathing;

    /// <summary>Fades a picture of the app in over the card, wherever its movement is. Done when the picture fills the screen.</summary>
    public async Task FadeIn(Brush picture)
    {
        if (_told is not null) _splash.Children.Remove(_told);
        if (_app is not { } app) return;
        ((Rectangle)app.Child).Fill = picture;
#if DEBUG
        Timing = $"app fades in {(DateTime.UtcNow - _covered).TotalMilliseconds:0} ms after the choice";
#endif
        Move(app, OpacityProperty, 1, 280, from: 0);
        await Task.WhenAll(_growing, Task.Delay(300));
    }

    /// <summary>Says below the picture what takes so long.</summary>
    internal void Tells(string words)
    {
        if (_splash.Visibility != Visibility.Visible) return;
        if (_told is not null) _splash.Children.Remove(_told);
        _told = Ui.Label(words, 26, maxWidth: 1300);
        (_told.HorizontalAlignment, _told.VerticalAlignment, _told.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, new Thickness(0, 0, 0, 150));
        _splash.Children.Add(_told);
        Move(_told, OpacityProperty, 0.85, 300, from: 0);
    }
    private TextBlock? _told;

    private void EndSplash()
    {
        _breathing?.Invoke();
        _breathing = null;
        _splash.Children.Clear();
        _app = null;
        _splash.Visibility = Visibility.Collapsed;
    }

    // ---- Plex ----

    /// <summary>Plex is ready, so there may be something to go on watching.</summary>
    public void PlexConnected()
    {
        (_plexNote, _plexResume, _recommended, _chosen) = (null, [], [], default);
        NewBoard(_shell.Images);
        Reload();
        Paint(0);
    }

    /// <summary>What one can go on watching, for the quick menu.</summary>
    internal List<PlexItem> Goes(int most) => _resume.Take(most).ToList();
    internal void Resume(PlexItem item) { if (item.Web is { } web) _openWeb(web); else _shell.Play(item); }

    private void NewBoard(ImageLoader images)
    {
        PutDown();
        _rowBox.Children.Clear();
        _board = new TileBoard(images, false) { RingBrush = _rowLight.Brush };
        _board.Clicked += () => Focus(Area.Rows, 0);
        _board.Activated += item =>
        {
            if (item.Door is { } door) _openPlugin(_doors.First(d => d.Id == door));
            else if (item.Web is { } web) _openWeb(web);
            else if (_resume.Contains(item)) _shell.Play(item);
            else if (item.Found is not null) Discover.Open(_shell, item, _discover.SamePlex);
            else Details.Open(_shell, item);
        };
        _board.MenuWanted += (_, at) => OfferRow(_board.TransformToAncestor(Window.GetWindow(this) is MainWindow w ? w.Root : this).Transform(at), true);
        _rowBox.Children.Add(_board);
        ShowRows(_board);
    }

    /// <summary>Somebody else watches. The page is as they arranged it, and nothing on it is from before.</summary>
    public void Afresh()
    {
        PutDown();
        if (_sheet is not null) LeaveSheet();
        (_area, _index, _infoShown) = (Area.Apps, 0, null);
        _discover.Forget();
        ArrangeCards(false);
        _theme.Take(HomeTheme.Of(Kept.Theme));
        Dress(HomeTheme.Of(Kept.Theme));
        BuildChips();
        Paint(0);
    }

    /// <summary>Plex cannot be used yet. The note says why, under its name.</summary>
    public void PlexUnavailable(string note)
    {
        _loadTurn++;
        (_plexNote, _plexResume, _recommended) = (note, [], []);
        if (_area == Area.Rows) (_area, _index) = (Area.Apps, 0);
        NewBoard(ImageLoader.Web); // The other services do not need Plex.
    }

    public async void Reload()
    {
        if (_board is not { } board || !IsVisible) return;
        var turn = ++_loadTurn;
        ShowRows(board);
        // Discover's rows come once the page is up, so they never hold up what is above them.
        _ = Dispatcher.InvokeAsync(_discover.Start, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (_plexNote is not null) return;
        try
        {
            var hubs = await _shell.Server.GetHomeAsync();
            for (var i = 0; i < 40 && _coming; i++) await Task.Delay(30);
            if (turn != _loadTurn || _board != board) return;
            _plexResume = hubs.Where(h => h.IsResume).SelectMany(h => h.Metadata!).Where(i => i.IsPlayable).DistinctBy(i => i.RatingKey).ToList();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; } // Keep what was there.
        ShowRows(board);
        _shell.LookAhead(_plexResume.Take(6));
        if (DateTime.UtcNow - _chosen < ChooseAgain) return;
        try
        {
            var chosen = await _shell.Server.GetRecommendedAsync(16, DateOnly.FromDateTime(DateTime.Now).DayNumber);
            if (turn != _loadTurn || _board != board) return;
            (_recommended, _chosen) = (chosen, DateTime.UtcNow);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        ShowRows(board);
    }

    /// <param name="focus">The title to have the focus, instead of the one that has it.</param>
    private void ShowRows(TileBoard board, string? focus = null)
    {
        if (_heldRow is not null) { _rowsWait = true; return; } // Nothing changes under a row that is being moved.
        var resume = _resume = WebShelf.Merge(_plexResume, _shelf.Places);
        var recommended = _recommended.Where(i => resume.All(r => r.RatingKey != i.RatingKey && r.GrandparentRatingKey != i.RatingKey)).ToList();
        var (selected, row, column) = (board.Selected, board.Row, board.Column);
        var lists = new List<(string Title, TileShape Shape, List<PlexItem> Items)>();
        if (resume.Count > 0) lists.Add((GoingRow, TileShape.Wide, resume));
        if (_doors.Count > 0) lists.Add((DoorsRow, TileShape.Door, _doorTiles));
        // Plex's own picks from the library are one more row of Discover, after what is like what was watched.
        var discover = _discover.Rows.Select(r => (r.Title, Shape: TileShape.Poster, r.Items)).ToList();
        if (recommended.Count > 0)
            discover.Insert(Math.Max(0, discover.FindLastIndex(r => r.Title is "Downloading" or "Recommended for you") + 1), ("From your Plex", TileShape.Poster, recommended));
        lists.AddRange(discover);
        _rowIds = [.. lists.Select(l => l.Title)];
        lists = HomeOrder.Sort(lists.Where(l => !_shell.Settings.HiddenRows.Contains(l.Title)).ToList(), l => l.Title, HomeOrder.Complete(_rowIds, _shell.Settings.RowOrder, false), false);
        var rows = lists.Select(l => new BoardRow(l.Title, l.Shape, l.Items.Count, i => l.Items[i]) { Going = l.Title == GoingRow }).ToList();
        // Stay on the same title when a row comes or goes above it.
        if (selected is not null && _area == Area.Rows)
        {
            var was = _rowTitles.ElementAtOrDefault(row);
            var at = lists.FindIndex(l => l.Title == was);
            if (at >= 0)
            {
                var key = focus ?? selected.RatingKey;
                var c = string.IsNullOrEmpty(key) ? -1 : lists[at].Items.FindIndex(i => i.RatingKey == key);
                (row, column) = (at, c >= 0 ? c : Math.Min(column, lists[at].Items.Count - 1));
            }
        }
        _rowTitles = lists.Select(l => (string?)l.Title).ToList();
        board.SetRows(rows, Math.Min(row, Math.Max(0, rows.Count - 1)), column);
        if (rows.Count == 0 && _area == Area.Rows) (_area, _index) = (Area.Apps, 0);
        PlaceRow();
        Settle();
        Paint(0);
    }

    /// <summary>The apps sit nearer the middle while there is nothing under them.</summary>
    private void Settle() => Move(_middleMove, TranslateTransform.YProperty, _board is { IsEmpty: false } ? 0 : AloneDrop - Lower / 2, 500);

    private bool TwoLines => _split < _cards.Count;
    /// <summary>How much further down everything under the apps is because of the line with games.</summary>
    private double Lower => TwoLines ? LineStep : 0;
    private double RowsAt => RowsTop + Lower;

    /// <summary>Lines the rows up with the apps. They run on to the edge of the page.</summary>
    private void PlaceRow()
    {
        if (_board is null) return;
        (_rowBox.Width, _board.Width, _board.Height) = (RowWidth, RowWidth, _board.FullHeight);
        Canvas.SetTop(_board, RowsAt);
    }

    /// <summary>The page is narrower than usual in a window that is less wide than 16:9.</summary>
    private double Room => ActualWidth > 2 * Side ? Math.Min(PageWidth, ActualWidth) : PageWidth;
    private double RowWidth => Middle.Beside(ActualWidth) > 0 ? PageWidth : ActualWidth;

    /// <summary>On a wide screen everything but the lights and the artwork stays 16:9, in the middle.</summary>
    private void PlaceColumn()
    {
        var wide = Middle.Beside(ActualWidth) > 0;
        _middle.Width = _infoPage.Width = Room;
        foreach (var l in _lines) l.Cards.Width = l.Halos.Width = Room - 2 * Side;
        _outsideBox.MaxWidth = _top.MaxWidth = wide ? PageWidth - 2 * Side : double.PositiveInfinity;
        _heroShade.Margin = new Thickness(Middle.Beside(ActualWidth) - 420, -260, 0, 0);
        _sheetPage.MaxWidth = wide ? PageWidth : double.PositiveInfinity;
        _middle.OpacityMask = _rowBox.OpacityMask = wide ? Middle.Fade : null;
    }

    // ---- Highlight ----

    private void Focus(Area area, int index)
    {
        PutDown();
        var from = _index;
        _area = area;
        if (area == Area.Apps) _index = index;
        Paint(Math.Sign(_index - from));
    }

    /// <summary>Settings lie over it.</summary>
    internal bool Sheeted => _sheet is not null;
    private double _floor;
    /// <summary>The row that is chosen stays above this much of the lower edge.</summary>
    internal double Floor { set { if (_floor == value) return; _floor = value; if (IsVisible && !Moving && _area == Area.Rows) Paint(0); } }

    private void Paint(int direction)
    {
        var lit = _cards.FindIndex(c => c.On);
        var beside = _area == Area.Apps && lit >= 0 && lit != _index && lit >= _split == _index >= _split;
        var from = beside ? (lit - _index) * (CardWidth + CardGap) + _cards[lit].RingAt : 0; // The frame glides over from the card that had it.
        for (var i = 0; i < _cards.Count; i++) _cards[i].SetFocus(_area == Area.Apps && i == _index, beside, from);
        RunLights();
        _topChips.Active = _area == Area.Top;
        if (_board is not null) _board.Active = _area == Area.Rows;
        // Scrolls far enough to show all of the highlighted row. The words at the top make room for it.
        var down = _area == Area.Rows && _board is { } rows && ActualHeight > 0 ? Math.Max(Lower, RowsAt + rows.BottomOfRow + 8 + _floor - ActualHeight) : 0;
        PageGoes(500);
        Move(_pageMove, TranslateTransform.YProperty, -down, 420);
        // Only the rows on the screen, and those it passes on the way, are drawn.
        if (_board is { } board && ActualHeight > 0) board.See(Math.Min(_seen, down) - RowsAt, Math.Max(_seen, down) + ActualHeight - RowsAt);
        _seen = down;
        Move(_heroFade, OpacityProperty, down > 0 ? 0 : 1, 260);
        foreach (var l in _lines) // One that would lie under the words about the title goes.
            foreach (var e in new[] { l.Cards, l.Halos }) Move(e, OpacityProperty, AppsTop + l.Number * LineStep - down < 200 ? 0 : 1, 260);
        if (down > 0 != _topHidden) // The bar at the top gives way too, once the rows run under it.
        {
            _topHidden = down > 0;
            Move(_top, OpacityProperty, _topHidden ? 0 : 1, 260);
            ShadeTheme();
        }

        var item = _area == Area.Rows ? _board?.Selected : null;
        ShowInfo(item, down > 0);
        var look = _area != Area.Rows ? _cards[_index].Look : item?.Door is { } door ? _doors.First(d => d.Id == door).Look : AppLook.All.First(l => l.App?.Id == item?.Web?.App);
        var plex = look is AppLook { App: null };
        var (title, subtitle) = item is null ? (look.Name, plex && _plexNote is { } note ? note : look.Tagline)
            : (item.DisplayTitle, string.Join("   ·   ", new[] { item.DisplaySubtitle, TimeLeft(item) }.Where(t => t.Length > 0)));
        if (title != _title.Text || subtitle != _subtitle.Text)
        {
            (_title.Text, _subtitle.Text) = (title, subtitle);
            Move(_hero, OpacityProperty, 1, 320, from: 0);
            Move(_heroMove, TranslateTransform.XProperty, 0, 380, from: 36 * direction);
        }
        _theme.Tint(look);
        Color[] colours = [look.Bright, look.Second, look.Deep];
        for (var i = 0; i < _blobs.Count; i++) Tint(_blobs[i].Brush, colours[i], _blobs[i].Alpha);
        Move(_parallax, TranslateTransform.XProperty, (2 - Column) * 60, 900);
        SlideApps();
        ShowArt(item ?? (plex && _area == Area.Apps ? _plexResume.FirstOrDefault() : null));
    }

    /// <summary>Keeps the highlighted app in view, with a piece of the next one showing that there is more.</summary>
    private void SlideApps()
    {
        const double step = CardWidth + CardGap;
        var room = Room - 2 * Side;
        foreach (var line in _lines)
        {
            var (start, count) = Span(line.Number);
            var shift = line.Shift;
            if (_index >= start && _index < start + count)
            {
                var x = Column * step + shift;
                shift = x < step * 0.5 ? -Column * step + (Column > 0 ? step * 0.5 : 0)
                    : x + CardWidth > room - step * 0.5 ? room - CardWidth - Column * step - (Column < count - 1 ? step * 0.5 : 0)
                    : shift;
            }
            shift = Math.Clamp(shift, Math.Min(0, room - (count * step - CardGap)), 0);
            if (shift == line.Shift) continue;
            line.Shift = shift;
            Move(line.Slide, TranslateTransform.XProperty, shift, 420);
        }
    }

    private int LineNow => _index >= _split ? 1 : 0;
    /// <summary>The place of the highlighted app in its line.</summary>
    private int Column => _index - Span(LineNow).Start;
    private (int Start, int Count) Span(int line) => line == 0 ? (0, _split) : (_split, _cards.Count - _split);
    private List<Card> CardsBeside(Card card) => _cards.IndexOf(card) is var at && at < 0 ? [] : _cards.IndexOf(card) < _split ? _cards[.._split] : _cards[_split..];
    private Line LineOf(Card card) => _lines[1].Has(card) ? _lines[1] : _lines[0];

    /// <summary>The app of a line that is right above or below the highlighted one, as they are on the screen.</summary>
    private int Nearest(int line)
    {
        var (start, count) = Span(line);
        if (line == LineNow || count == 0) return _index;
        return start + Math.Clamp((int)Math.Round(Column + (_lines[LineNow].Shift - _lines[line].Shift) / (CardWidth + CardGap)), 0, count - 1);
    }

    /// <summary>A line of apps. More of them than fit on one screen slide along with the highlight.</summary>
    private sealed class Line
    {
        public int Number { get; }
        public Canvas Cards { get; }
        public Canvas Halos { get; }
        public TranslateTransform Slide { get; } = new();
        public double Shift { get; set; }

        public Line(int number)
        {
            Number = number;
            Canvas Place() => new()
            {
                Width = PageWidth - 2 * Side, Height = CardHeight, VerticalAlignment = VerticalAlignment.Top, RenderTransform = Slide,
                Margin = new Thickness(Side, AppsTop + number * LineStep, Side, 0),
            };
            (Cards, Halos) = (Place(), Place());
        }

        public bool Has(Card card) => Cards.Children.Contains(card);
        public void Take(Card card) { Cards.Children.Add(card); Halos.Children.Add(card.Halo); }
        public void Drop(Card card) { Cards.Children.Remove(card); Halos.Children.Remove(card.Halo); }
    }

    private static string TimeLeft(PlexItem i) => i.ViewOffset > 0 && i.Duration > i.ViewOffset ? Ui.Duration(i.Duration - i.ViewOffset) + " left" : "";

    /// <summary>Waits a moment first, so running along a row does not load artwork for every title passed.</summary>
    private async void ShowArt(PlexItem? item)
    {
        var art = item?.Art ?? item?.Thumb;
        var turn = ++_artTurn;
        if (art == _artShown || _themed) return;
        BitmapSource? image = null;
        if (art is not null)
        {
            await Task.Delay(180);
            if (turn != _artTurn) return;
            var (from, key) = ImageLoader.For(item!, art, 1920, 1080, _shell.Images);
            image = await from.LoadAsync(key, 1920, CancellationToken.None);
            if (turn != _artTurn) return;
        }
        _artShown = image is null ? null : art;
        Move(_art[_artFront], OpacityProperty, 0, 700);
        if (image is null) return;
        _artFront = 1 - _artFront;
        var next = _art[_artFront];
        next.Source = image;
        Move(next, OpacityProperty, 0.5, 900);
        if (!Rich) return;
        var zoom = (ScaleTransform)next.RenderTransform;
        // At most 2 pixels a step even on a wide 4K screen, so a faster screen has nothing to gain from more.
        Move(zoom, ScaleTransform.ScaleXProperty, 1, 6000, from: 1.08, rate: 60);
        Move(zoom, ScaleTransform.ScaleYProperty, 1, 6000, from: 1.08, rate: 60);
    }

    private static Image NewArt() => new()
    {
        Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0, RenderTransform = new ScaleTransform(), RenderTransformOrigin = new Point(0.5, 0.5), IsHitTestVisible = false,
    };

    private void Open()
    {
        if (_cards[_index].Plugin is { } plugin) _openPlugin(plugin);
        else _open(((AppLook)_cards[_index].Look).App);
    }

    // ---- Settings and messages, over the page ----

    public void OpenSettings() => OpenPage("Settings", new SettingsScreen(_shell));
    public void OpenSettings(string section) => OpenPage("Settings", new SettingsScreen(_shell).At(section));
    /// <summary>The settings or a message, while they lie over the page.</summary>
    public Screen? Sheet => _sheet;

    private void OpenPage(string name, Screen settings)
    {
        var title = Ui.Label(name, 50, bold: true).Margin(Side, 54, 0, 10);
        settings.SetActive(true);
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        SetRow(settings, 1);
        page.Children.Add(title);
        page.Children.Add(settings);
        OpenSheet(settings, page);
        settings.OnShown();
    }

    /// <summary>Leaves a way to update at the top of the page, for whoever chose to do it later.</summary>
    public void OfferUpdate(Action update)
    {
        if (_update is not null) return;
        _update = update;
        BuildChips();
        Move(_topChips.Children.Cast<Chip>().First(c => c.Label == UpdateNow), OpacityProperty, 1, 600, from: 0);
    }
    private Action? _update;
    private const string UpdateNow = "Update now";

    internal const string Magnifier = "M10.5 4A6.5 6.5 0 1 0 10.5 17A6.5 6.5 0 1 0 10.5 4M15.3 15.3L20 20";

    private const double FaceSize = 44;
    private (string Look, FrameworkElement Picture, AvatarView View)? _face;

    /// <summary>The icon of whoever is here. It is kept, so that it doesn't start anew each time something in the party changes. Null while nobody was chosen.</summary>
    private FrameworkElement? OwnFace()
    {
        var who = _shell.Settings.Now is { } v ? new Person(v.Id, v.Name, Faces.Near(v.Avatar), v.Colour) { Avatar = v.Avatar } : _shell.Link.Me;
        if (who is null) { _face = null; return null; }
        var look = $"{who.Avatar} {who.Face} {who.Colour}";
        if (_face is { } f && f.Look == look) return f.Picture;
        var picture = Faces.Of(who, FaceSize, AvatarAct.Idle, out var view);
        view.Still = !_drifting;
        _face = (look, picture, view);
        return picture;
    }

    /// <summary>
    /// Search, all settings, and the quick menu with everything else, which is one's own icon. A sign on that says when somebody invites or wrote something.
    /// </summary>
    internal void BuildChips()
    {
        static string Of(Chip c) => c.Tag as string ?? c.Label;
        var at = _topChips.Children.Count > 0 ? Of((Chip)_topChips.Children[_topChips.Index]) : null;
        _topChips.Clear();
        _topChips.Add("Search", () => _shell.Open(new SearchScreen(_shell, true)), 22).Icon(Magnifier);
        if (_shell.Settings.Viewers.Count > 1 && _shell.Settings.Now is { } who)
        {
            var chip = _topChips.Add(who.Name, () => (_shell as MainWindow)?.AskWho(), 22);
            if (_shell.Link.Joined) chip.Icon(MenuIcons.Person); else chip.Show(who.Face(38)); // The same icon twice would only confuse.
            chip.Tag = "profile";
        }
        if (_update is not null) _topChips.Add(UpdateNow, _update, 22).Icon(MenuIcons.Update).Current = true;
        foreach (Chip c in _topChips.Children) (c.Rest, c.CornerRadius) = (Glassy, new CornerRadius(14));
        if (_theme.Theme.Id == "planes" && Kept.Theme == "planes" && !ThemeView.Broken)
        {
            var planes = _topChips.Add(PlanesScreen.Title, () => (_shell as MainWindow)?.ChoosePlanes(), 22);
            (planes.Only(PlaneLook.Shape).Padding, planes.CornerRadius, planes.Rest) = (new Thickness(13), new CornerRadius(27), Glassy);
        }
        if (_theme.Theme.Id == "arcade" && Kept.Theme == "arcade" && !ThemeView.Broken)
        {
            CranePage.Ahead();
            var arcade = _topChips.Add(ArcadeScreen.Title, () => (_shell as MainWindow)?.ChooseArcade(), 22);
            (arcade.Only(ArcadeScreen.Shape).Padding, arcade.CornerRadius, arcade.Rest) = (new Thickness(13), new CornerRadius(27), Glassy);
        }
        {
            var settings = _topChips.Add("Settings", OpenSettings, 22);
            (settings.Only(MenuIcons.Settings).Padding, settings.CornerRadius, settings.Rest) = (new Thickness(13), new CornerRadius(27), Glassy);
        }
        {
            var party = _topChips.Add("Menu", _shell.OpenMenu, 22);
            if (OwnFace() is { } face) party.Round(face); else (party.Only(MenuIcons.Person).Padding, party.CornerRadius) = (new Thickness(13), new CornerRadius(27));
            party.Rest = Glassy;
            party.Badge(_shell.Together?.NewsIcon);
        }
        _topChips.Focus(Math.Max(0, _topChips.Children.Cast<Chip>().ToList().FindIndex(c => Of(c) == at)));
    }

    public void ShowMessage(string title, string detail)
    {
        var message = new MessageScreen(title, detail, ("OK", LeaveSheet));
        OpenSheet(message, message);
    }

    // The page and what opens over it are two steps of one way in: the page comes closer and passes, and the settings follow from behind it. Back is the same way out.
    private const double Near = 1.07, Far = 0.94;
    private const int OutTime = 240, InTime = 380;
    private static readonly IEasingFunction Gently = new QuinticEase { EasingMode = EasingMode.EaseOut };
    private readonly ScaleTransform _sheetDepth = new();
    private int _sheetTurn;
    private DateTime _entered;

    private static void Step(ScaleTransform depth, double to, int ms, int delay = 0, double? from = null)
    {
        Move(depth, ScaleTransform.ScaleXProperty, to, ms, delay, from, Gently);
        Move(depth, ScaleTransform.ScaleYProperty, to, ms, delay, from, Gently);
    }

    /// <summary>
    /// The page moves as one picture, so that its letters and tiles are not drawn anew for each frame. Standing still it is drawn as always, except over a theme:
    /// WPF would then put together every letter and tile again for each picture of the theme, which took a slower PC longer than there is time.
    /// </summary>
    private void AsOne(bool on) { _asOne = on; KeepStage(); }
    private bool _asOne;

    /// <summary>What changes on the page is still drawn at once, and only that.</summary>
    private void KeepStage()
    {
#if DEBUG
        if (Anew && !_asOne) { _stage.CacheMode = null; return; }
#endif
        if (!_asOne && !(_themed && IsVisible && _sheet is null && !_going.IsEnabled)) { _stage.CacheMode = null; return; }
        var scale = ((LayoutTransform as ScaleTransform)?.ScaleY ?? 1) * VisualTreeHelper.GetDpi(this).DpiScaleY;
        // At rest its dots lie on those of the screen, or letters would get soft: it begins in the corner of the page, and not where some card or light does that
        // reaches past the edge. While it moves they must not, or it would go in steps.
        _content.ClipToBounds = !_asOne;
        if (_stage.CacheMode is BitmapCache { RenderAtScale: var had } kept && had == scale) kept.SnapsToDevicePixels = !_asOne;
        else _stage.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = !_asOne };
    }

    /// <summary>Things on the page move for so many milliseconds. Drawing them into a picture first would only take longer, so it waits until the last of them, a gleam, is over.</summary>
    private void PageGoes(int ms)
    {
        _theme.PageMoves(ms);
        _going.Stop();
        _going.Start();
        KeepStage();
    }
    private readonly DispatcherTimer _going = new() { Interval = TimeSpan.FromMilliseconds(1200) };

#if DEBUG
    /// <summary>For tools/Smooth: all of the page is drawn for each picture, to see what that costs.</summary>
    internal static bool Anew;
#endif

    /// <summary>Puts the page and the sheet where they belong when nothing moves.</summary>
    private void Settled()
    {
        _sheetTurn++;
        _coming = false;
        AsOne(false);
        var open = _sheet is not null;
        foreach (var d in new[] { _depth, _sheetDepth })
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) { d.BeginAnimation(p, null); d.SetValue(p, 1.0); }
        foreach (var (e, opacity) in new (UIElement, double)[] { (_stage, 1), (_sheetBox, 1), (_sheetShade, open && _sheet is not (ThemePicker or PlanesScreen) ? SheetShade : 0) }) { e.BeginAnimation(OpacityProperty, null); e.Opacity = opacity; }
        _stage.Visibility = open ? Visibility.Hidden : Visibility.Visible;
        _sheetBox.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) { _sheetPage.Children.Clear(); (_theme.Free, _theme.FreeTakes, _theme.Fluent) = (0, FreeTakes, false); }
    }
    /// <summary>Dark enough to read on, and still with a trace of the light and the picture of the page.</summary>
    private const double SheetShade = 0.86;

    private async void OpenSheet(Screen screen, UIElement content)
    {
        PutDown();
        CloseSheet();
        _sheet = screen;
        var turn = ++_sheetTurn;
        _sheetPage.Children.Add(content);
        _sheetBox.BeginAnimation(OpacityProperty, null);
        _sheetBox.Opacity = 0;
        _sheetBox.Visibility = Visibility.Visible;
        Drift(false);
        // All of the page is laid out before anything moves, so that this takes nothing from the movement.
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        if (turn != _sheetTurn) return;
        if (DateTime.UtcNow - _entered < TimeSpan.FromMilliseconds(400)) _stage.Visibility = Visibility.Hidden; // It was on its way in, so nobody has seen it yet.
        else
        {
            AsOne(true);
            Step(_depth, Near, InTime);
            Move(_stage, OpacityProperty, 0, 190);
        }
        Move(_sheetShade, OpacityProperty, SheetShade, InTime);
        Step(_sheetDepth, 1, InTime, 50, from: Far);
        Move(_sheetBox, OpacityProperty, 1, OutTime, 100, from: 0);
        await Task.Delay(InTime + 80);
        if (turn != _sheetTurn) return;
        _stage.Visibility = Visibility.Hidden;
        AsOne(false);
        foreach (var a in _art) // Covered by now, so the slow zoom may as well be over.
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) ((ScaleTransform)a.RenderTransform).BeginAnimation(p, null);
    }

    /// <summary>At once, for what comes over the page next.</summary>
    private void CloseSheet()
    {
        if (_sheet is null) return;
        _sheet.Close();
        _sheet = null;
        Settled();
        Touch();
    }

    /// <summary>Back to the page. It takes the buttons right away, while the sheet is still on its way out.</summary>
    private async void LeaveSheet()
    {
        if (_sheet is null) return;
        if (_sheet is PlanesScreen planes) { LeavePlanes(planes); return; }
        if (_sheet is ThemePicker) _ = TidyThemes();
        _sheet.Close();
        _sheet = null;
        var turn = ++_sheetTurn;
        Uncover();
        _stage.Visibility = Visibility.Visible;
        AsOne(true);
        Step(_sheetDepth, Far, InTime);
        Move(_sheetBox, OpacityProperty, 0, 150);
        Move(_sheetShade, OpacityProperty, 0, InTime);
        Step(_depth, 1, InTime + 60, 30, from: Near);
        Move(_stage, OpacityProperty, 1, 280, 90, from: 0);
        await Task.Delay(InTime + 100);
        if (turn != _sheetTurn) return;
        Settled();
        Touch();
    }

    /// <summary>Out of the settings and up to the apps, for a button that means the home page.</summary>
    public void ToApps()
    {
        if (Covering) return;
        PutDown();
        if (_sheet is null && _area == Area.Apps) return;
        if (_area != Area.Apps) Focus(Area.Apps, _index);
        if (_sheet is not null) LeaveSheet();
        Sounds.Play(Cue.Home);
    }

    // ---- Remote and mouse ----

    /// <summary>Returns false when the key was not used.</summary>
    public bool OnNav(Nav key)
    {
        Touch();
        if (_sheet is { } sheet)
        {
            if (sheet.OnNav(key)) return true;
            if (key == Nav.Back) { LeaveSheet(); Sounds.Play(Cue.Move); }
            return key != Nav.Menu;
        }
        if (Moving) { Place(key); return true; }
        if (key == Nav.Menu && _area == Area.Apps) { OfferCard(_cards[_index], null); return true; }
        if (key == Nav.Menu && _area == Area.Rows && _board is { IsEmpty: false }) { OfferRow(null, false); return true; }
        switch (_area)
        {
            case Area.Top:
                if (key is Nav.Down or Nav.Back) { Focus(Area.Apps, key == Nav.Down ? Nearest(0) : _index); Sounds.Play(Cue.Move); return true; }
                return _topChips.OnNav(key);
            case Area.Rows:
                if (key == Nav.Back || (key == Nav.Up && _board?.Row == 0)) { Focus(Area.Apps, key == Nav.Up && TwoLines ? Nearest(1) : _index); Sounds.Play(Cue.Move); return true; }
                if (_board?.OnNav(key) != true) return false;
                if (IsVisible && !Covering) Paint(key == Nav.Left ? -1 : 1);
                return true;
        }
        switch (key)
        {
            case Nav.Left: if (Column > 0) { Focus(Area.Apps, _index - 1); Sounds.Play(Cue.Move); } return true;
            case Nav.Right: if (Column < Span(LineNow).Count - 1) { Focus(Area.Apps, _index + 1); Sounds.Play(Cue.Move); } return true;
            case Nav.Up when LineNow == 1: Focus(Area.Apps, Nearest(0)); Sounds.Play(Cue.Move); return true;
            case Nav.Down when LineNow == 0 && TwoLines: Focus(Area.Apps, Nearest(1)); Sounds.Play(Cue.Move); return true;
            case Nav.Up: Focus(Area.Top, 0); Sounds.Play(Cue.Move); return true;
            case Nav.Down: if (_board is { IsEmpty: false }) { Focus(Area.Rows, 0); Sounds.Play(Cue.Move); } return true;
            case Nav.Select: Open(); return true;
            default: return false;
        }
    }

    /// <summary>What is in focus here, for those who follow along.</summary>
    internal Browsing Looks(Func<PlexItem?, string, Browsing?> title) =>
        _area == Area.Rows && _board?.Selected is { Door: { } door } way ? new(Browsing.Home) { Name = "VibeCast", Item = $"vibecast/{door}", Title = way.Title, Detail = way.Tagline }
        : _area == Area.Rows && title(_board?.Selected, Browsing.Home) is { } t ? t : new(Browsing.Home) { Name = "VibeCast", Item = _cards[_index].Id, Title = _cards[_index].Look.Name, Detail = _cards[_index].Look.Tagline };

#if DEBUG
    internal string Where => $"area={_area} floor={_floor} down={_seen:0} at={_pageMove.Y:0} app={_index} top={(_topChips.Children[_topChips.Index] as Chip)?.Label} row={_board?.Row},{_board?.Column} held={_held?.Look.Name ?? _heldRow} apps={string.Join(",", _cards.Take(_split).Select(c => c.Look.Name))} games={string.Join(",", _cards.Skip(_split).Select(c => c.Look.Name))} rows={string.Join(",", _rowTitles)}";
#endif

    /// <summary>Home and End: to the first or last of the line in focus.</summary>
    internal void ToEnd(bool last)
    {
        Touch();
        if (Moving) return;
        var (start, count) = Span(LineNow);
        var to = last ? start + count - 1 : start;
        if (_area == Area.Top) _topChips.Focus(last ? _topChips.Children.Count - 1 : 0);
        else if (_area == Area.Rows) { _board?.ToEnd(last); Paint(last ? 1 : -1); }
        else if (to != _index) { Focus(Area.Apps, to); Sounds.Play(Cue.Move); }
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        // Windows also reports movement when something slides under a pointer that is lying still.
        var p = e.GetPosition(this);
        _moved = _mouse.X >= 0 && (p - _mouse).Length > 1;
        _mouse = p;
        if (_wheeled && (p - _wheeledAt).Length > 40) _wheeled = false;
        if (_moved) { Touch(); Drag(e); }
    }

    private readonly WheelSteps _wheel = new(), _sideWheel = new();
    /// <summary>The wheel moved the page, and since then the pointer only shook. The apps that slid under it don't take the highlight back.</summary>
    private bool _wheeled;
    private Point _wheeledAt;

    /// <summary>The wheel goes up and down through the rows, and with Shift or tilted along the one in focus.</summary>
    /// <param name="delta">As Windows tells it: more than 0 is up, and to the right when it goes sideways.</param>
    internal void Wheel(int delta, bool sideways)
    {
        if (_sheet is not null || Covering || Moving) return;
        var steps = (sideways ? _sideWheel : _wheel).Turn(delta, Environment.TickCount64);
        (_wheeled, _wheeledAt) = (true, _mouse);
        for (; steps != 0; steps -= Math.Sign(steps))
        {
            // The buttons at the top are for clicking. The wheel ends at the apps.
            if (!sideways && steps > 0 && (_area == Area.Top || (_area == Area.Apps && LineNow == 0))) break;
            OnNav(sideways ? steps > 0 ? Nav.Right : Nav.Left : steps > 0 ? Nav.Up : Nav.Down);
        }
    }

    private void Touch()
    {
        _touched = DateTime.UtcNow;
        if (IsVisible && !Covering && _sheet is null && _sheetBox.Visibility != Visibility.Visible) Drift(true);
    }

    // ---- Movement ----

    private void Tick()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToShortTimeString();
        _date.Text = $"{now:dddd}, {now:M}";
        LoadTiles(); // The window may have another size by now.
        Drift(!Covering && _sheet is null && DateTime.UtcNow - _touched < IdleAfter && Window.GetWindow(this)?.WindowState != WindowState.Minimized);
    }

    /// <summary>
    /// Whether movement that is only there for its looks is worth it. Not without a graphics card, where the processor would draw the whole screen each time,
    /// and not when Windows asks for less movement, as it does over remote desktop.
    /// </summary>
    internal static bool Rich =>
#if DEBUG
        Dev.Motion ||
#endif
        (SystemParameters.ClientAreaAnimation && RenderCapability.Tier >> 16 > 0);

    /// <summary>
    /// Starts an animation without an end, and returns what stops it. Replacing or hiding it is not enough:
    /// its clock would keep the window busy until the memory is cleaned up.
    /// </summary>
    private static Action Endless(IAnimatable target, DependencyProperty property, AnimationTimeline a)
    {
        var clock = a.CreateClock();
        target.ApplyAnimationClock(property, clock);
        return () =>
        {
            clock.Controller!.Remove();
            target.ApplyAnimationClock(property, null);
        };
    }
    private readonly Dictionary<(TranslateTransform, DependencyProperty), Action> _stops = [];

    /// <summary>A light travels around the frame of what has the focus, as long as the rest of the page moves too.</summary>
    private void RunLights()
    {
        RunTheme();
        if (_face?.View is { } view) view.Still = !_drifting;
        foreach (var c in _all) c.Light.Running = _drifting && _area == Area.Apps && c.On;
        _rowLight.Running = _drifting && _area == Area.Rows;
    }

    private void Drift(bool on)
    {
        on &= Rich;
        if (_drifting == on) { RunTheme(); return; }
        _drifting = on;
        RunLights();
        foreach (var (move, property, by, seconds) in _drift)
        {
            // Taken away rather than paused, because even a paused animation keeps the processor busy.
            var at = move.GetValue(property);
            if (_stops.Remove((move, property), out var stop)) stop();
            move.SetValue(property, at);
            if (!on || _glow.Visibility != Visibility.Visible) continue;
            var a = new DoubleAnimation(-by, by, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Swing, BeginTime = -_drifted.Elapsed, // Goes on from where it stopped.
            };
            Timeline.SetDesiredFrameRate(a, 15); // So slow and soft that a step changes no pixel by more than about one shade.
            _stops[(move, property)] = Endless(move, property, a);
        }
        if (on) _drifted.Start(); else _drifted.Stop();
    }

    private void Blob(double size, byte alpha, double left, double top, double dx, double dy, int seconds)
    {
        var brush = new RadialGradientBrush { GradientStops = { new(Colors.Transparent, 0), new(Colors.Transparent, 0.45), new(Colors.Transparent, 1) } };
        var move = new TranslateTransform(-dx, -dy);
        _glow.Children.Add(new Ellipse { Width = size, Height = size, Fill = brush, RenderTransform = move, Tag = new Point(left, top), IsHitTestVisible = false });
        _blobs.Add((brush, alpha));
        _drift.Add((move, TranslateTransform.XProperty, dx, seconds));
        _drift.Add((move, TranslateTransform.YProperty, dy, seconds * 0.7));
    }

    private void PlaceBlobs()
    {
        foreach (Ellipse e in _glow.Children)
        {
            var at = (Point)e.Tag;
            Canvas.SetLeft(e, at.X * ActualWidth);
            Canvas.SetTop(e, at.Y * ActualHeight);
        }
    }

    private static void Tint(RadialGradientBrush brush, Color c, byte alpha)
    {
        byte[] alphas = [alpha, (byte)(alpha * 0.4), 0];
        for (var i = 0; i < 3; i++)
            brush.GradientStops[i].BeginAnimation(GradientStop.ColorProperty,
                new ColorAnimation(Color.FromArgb(alphas[i], c.R, c.G, c.B), TimeSpan.FromMilliseconds(800)) { EasingFunction = Out });
    }

    /// <summary>A trace of noise. Without it, wide dark gradients show steps on a TV.</summary>
    private static ImageBrush Grain()
    {
        const int n = 128;
        var random = new Random(7);
        var pixels = new uint[n * n];
        for (var i = 0; i < pixels.Length; i++)
        {
            var a = (uint)random.Next(0, 9);
            pixels[i] = random.Next(2) == 0 ? a << 24 : (a << 24) | (a << 16) | (a << 8) | a;
        }
        var b = new ImageBrush(BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, pixels, n * 4))
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, n, n), ViewportUnits = BrushMappingMode.Absolute,
        };
        b.Freeze();
        return b;
    }

    internal static void Move(IAnimatable target, DependencyProperty property, double to, int ms, int delay = 0, double? from = null, IEasingFunction? ease = null, int? rate = null) =>
        Ui.Move(target, property, to, ms, delay, from, ease, rate);

    /// <summary>One app: its picture, with its mark and name at the left. Lights up, grows and gains some depth when highlighted.</summary>
    private sealed class Card : Grid
    {
        /// <summary>The picture reaches past the card on all sides, for the movement.</summary>
        public const double ArtWidth = CardWidth + 28, ArtHeight = ArtWidth * 530 / 800;
        private const double Inset = 26, MarkTall = 60, MarkWide = 122, Rest = 0.2;
        private readonly ScaleTransform _scale = new(), _markScale = new(), _backScale = new(), _frontScale = new();
        private readonly TranslateTransform _lift = new(), _rise = new(), _slide = new(), _sheenMove = new(-320, 0), _frontMove = new();
        private readonly Rectangle _dim;
        private readonly Border _ring;
        private readonly Visual _body, _edge;
        private readonly Canvas _mark;
        private readonly Point _markCentre;
        private readonly TileArt? _art;
        private readonly Image _back, _front;
        private int _loading;
        /// <summary>How much larger the highlighted one is, and how much higher.</summary>
        public const double Lit = 1.1, Lift = -8;
        private bool _on;
        private readonly TranslateTransform _ringMove = new();
        public bool On => _on;
        public double RingAt => _ringMove.X;
        public RingLight Light { get; }
        public Look Look { get; }
        public PluginApp? Plugin { get; }
        public bool ForGames => HomeOrder.IsGames(Id, Plugin?.Games is not null);
        /// <summary>The light around it, which lies under all cards.</summary>
        public Rectangle Halo { get; }
        /// <summary>The size of the square that the mark is drawn on.</summary>
        public double MarkSize { get; }

        public Card(Look look, PluginApp? plugin, TileArt? art)
        {
            (Look, Plugin, _art) = (look, plugin, art);
            (Width, Height) = (CardWidth, CardHeight);
            Cursor = Cursors.Hand;
            RenderTransformOrigin = new Point(0.5, 0.5);
            RenderTransform = new TransformGroup { Children = { _scale, _lift, _rise, _slide } };

            var (r, g, b) = (look.Bright.R, look.Bright.G, look.Bright.B);
            var light = new RadialGradientBrush(Color.FromArgb(0xC0, r, g, b), Color.FromArgb(0, r, g, b));
            light.Freeze();
            Halo = new Rectangle { Fill = light, Width = CardWidth + 260, Height = CardHeight + 240, Margin = new Thickness(-130, -120, 0, 0), Opacity = 0, IsHitTestVisible = false, RenderTransform = _slide };

            _back = Layer(_backScale);
            _front = Layer(new TransformGroup { Children = { _frontScale, _frontMove } });

            // The marks differ in shape: all are made as large as fits the same corner, and stand on the same line.
            var paths = look.Marks.Select(m => (Shape: Geometry.Parse(m.Path), m.Opacity)).ToList();
            var bounds = paths.Aggregate(Rect.Empty, (all, p) => Rect.Union(all, p.Shape.Bounds));
            var k = bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0 ? 1 : Math.Min(MarkTall / bounds.Height, MarkWide / bounds.Width);
            if (bounds.IsEmpty) bounds = new Rect(0, 0, 24, 24);
            MarkSize = 24 * k;
            _markCentre = new Point((12 - bounds.X) * k, (12 - bounds.Y) * k);
            _mark = new Canvas { Width = bounds.Width * k, Height = bounds.Height * k, HorizontalAlignment = HorizontalAlignment.Left, RenderTransformOrigin = new Point(0, 1), RenderTransform = _markScale };
            foreach (var (shape, opacity) in paths)
                _mark.Children.Add(new Path { Data = shape, Fill = Brushes.White, Opacity = opacity, RenderTransform = new MatrixTransform(k, 0, 0, k, -bounds.X * k, -bounds.Y * k) });
            var name = Ui.Label(look.Name, 27, bold: true).Margin(0, 14, 0, 0);
            var face = Ui.Stack(_mark, name);
            (face.VerticalAlignment, face.Margin) = (VerticalAlignment.Bottom, new Thickness(Inset, 0, 0, 20));

            // The app's own dark colour behind the words, whatever the picture is.
            var (d, shade) = (look.Deep, new LinearGradientBrush { StartPoint = new Point(0, 0.75), EndPoint = new Point(0.72, 0.3) });
            foreach (var (at, alpha) in new[] { (0, (byte)0xF0), (0.4, (byte)0xB8), (0.72, (byte)0x48), (1.0, (byte)0) }) shade.GradientStops.Add(new(Color.FromArgb(alpha, d.R, d.G, d.B), at));
            shade.Freeze();

            var shine = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                GradientStops = { new(Color.FromArgb(0, 255, 255, 255), 0), new(Color.FromArgb(0x48, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 1) },
            };
            shine.Freeze();
            var sheen = new Rectangle
            {
                Width = 190, Height = CardHeight, Fill = shine, IsHitTestVisible = false,
                RenderTransform = new TransformGroup { Children = { new SkewTransform(-18, 0), _sheenMove } },
            };
            _dim = new Rectangle { Fill = Ui.Background, Opacity = Rest };
            var round = new RectangleGeometry(new Rect(0, 0, CardWidth, CardHeight), 22, 22);
            round.Freeze();
            var picture = new Canvas { Children = { _back, _front } };
            if (art is null) Plain(picture, look, paths, bounds);
            var body = new Grid { Clip = round, Children = { new Rectangle { Fill = look.Fill() }, picture, _dim, new Rectangle { Fill = shade }, face, new Canvas { Children = { sheen } } } };
            var edge = new LinearGradientBrush(Color.FromArgb(0x50, 255, 255, 255), Color.FromArgb(0x10, 255, 255, 255), 90);
            edge.Freeze();
            // White with a trace of the app's own colour, which goes around.
            Light = new RingLight(Colors.White, Color.FromRgb((byte)((r + 60) / 1.24), (byte)((g + 60) / 1.24), (byte)((b + 60) / 1.24)));
            _ring = new Border
            {
                RenderTransform = _ringMove, BorderBrush = Light.Brush, BorderThickness = new Thickness(4), CornerRadius = new CornerRadius(29),
                Margin = new Thickness(-8), Opacity = 0, IsHitTestVisible = false,
            };
            var rim = new Rectangle { Stroke = edge, StrokeThickness = 1.5, RadiusX = 22, RadiusY = 22, IsHitTestVisible = false };
            Children.Add(body);
            Children.Add(rim);
            (_body, _edge) = (body, rim);
            Children.Add(_ring);
            foreach (var a in new[] { _left, _right }) Children.Add(a);
        }

        private static Image Layer(Transform move)
        {
            var i = new Image { Width = ArtWidth, Height = ArtHeight, Stretch = Stretch.Fill, RenderTransformOrigin = new Point(0.6, 0.5), RenderTransform = move };
            Canvas.SetLeft(i, (CardWidth - ArtWidth) / 2);
            Canvas.SetTop(i, (CardHeight - ArtHeight) / 2);
            return i;
        }

        /// <summary>For a plugin without a picture: rings and light in its colours, and its own mark, large and faint.</summary>
        private void Plain(Canvas on, Look look, List<(Geometry Shape, double Opacity)> paths, Rect bounds)
        {
            var back = new Canvas { RenderTransform = _backScale, Width = CardWidth, Height = CardHeight, RenderTransformOrigin = new Point(0.7, 0.5) };
            void Round(double x, double y, double radius, Brush? fill, Brush? line, double opacity)
            {
                var e = new Ellipse { Width = 2 * radius, Height = 2 * radius, Fill = fill, Stroke = line, StrokeThickness = 1.4, Opacity = opacity };
                Canvas.SetLeft(e, x - radius);
                Canvas.SetTop(e, y - radius);
                back.Children.Add(e);
            }
            RadialGradientBrush Glow(Color c)
            {
                var g = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
                g.Freeze();
                return g;
            }
            Round(270, 20, 210, Glow(look.Bright), null, 0.9);
            Round(330, 210, 170, Glow(look.Second), null, 0.8);
            for (var i = 0; i < 4; i++) Round(236, 100, 62 + 34 * i, null, Brushes.White, 0.26 - 0.055 * i);
            on.Children.Insert(0, back);
            var k = Math.Min(118 / bounds.Height, 128 / bounds.Width);
            var front = new Canvas { Opacity = 0.34, RenderTransform = new TransformGroup { Children = { _frontScale, _frontMove } }, RenderTransformOrigin = new Point(0.5, 0.5), Width = 128, Height = 118 };
            foreach (var (shape, opacity) in paths)
                front.Children.Add(new Path { Data = shape, Fill = Brushes.White, Opacity = opacity, RenderTransform = new MatrixTransform(k, 0, 0, k, 64 - (bounds.X + bounds.Width / 2) * k, 59 - (bounds.Y + bounds.Height / 2) * k) });
            Canvas.SetLeft(front, 236 - 64);
            Canvas.SetTop(front, 100 - 59);
            on.Children.Add(front);
        }

        public async Task Load(int pixels)
        {
            if (_art is null) return;
            var turn = ++_loading;
            var first = _back.Source is null;
            var (back, front) = await _art.Load(pixels);
            if (turn != _loading) return;
            (_back.Source, _front.Source) = (back, front);
            if (first && IsVisible && Opacity > 0) foreach (var i in new[] { _back, _front }) Move(i, OpacityProperty, 1, 260, from: 0);
        }

        /// <summary>Lays the same picture over something that is as large as the screen, for the card that grows.</summary>
        public void Paint(Grid on)
        {
            foreach (var i in new[] { _back, _front })
                if (i.Source is { } s) on.Children.Add(new Image { Source = s, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        }

        /// <summary>What it looks like now, drawn as large as asked for. Its corners are not cut off.</summary>
        public ImageSource Print(int width, int height)
        {
            var (all, v) = (new Rect(0, 0, CardWidth, CardHeight), new DrawingVisual { Transform = new ScaleTransform(width / CardWidth, height / CardHeight) });
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(Look.Fill(), null, all);
                foreach (var part in new Visual[] { _body, _edge }) dc.DrawRectangle(new VisualBrush(part) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, Stretch = Stretch.Fill }, null, all);
            }
            var print = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            print.Render(v);
            print.Freeze();
            return print;
        }

        public Point MarkCentre(Visual within) => _mark.TransformToAncestor(within).Transform(_markCentre);

        /// <param name="beside">The frame passes between this card and another one, instead of fading.</param>
        /// <param name="from">How far away it comes from.</param>
        public void SetFocus(bool on, bool beside, double from)
        {
            if (_on == on) return;
            _on = on;
            SetZIndex(this, on ? 1 : 0);
            var ease = on ? Spring : Out;
            var ms = on ? 360 : 240;
            void Scale(ScaleTransform s, double to, int time, IEasingFunction how)
            {
                Move(s, ScaleTransform.ScaleXProperty, to, time, ease: how);
                Move(s, ScaleTransform.ScaleYProperty, to, time, ease: how);
            }
            Scale(_scale, on ? Lit : 1, ms, ease);
            Scale(_markScale, on ? 1.08 : 1, ms + 120, ease);
            // What is in front comes nearer than what is behind it, which gives the picture depth.
            Scale(_backScale, on ? 1.03 : 1, on ? 900 : 400, Out);
            Scale(_frontScale, on ? 1.07 : 1, on ? 900 : 400, Out);
            Move(_frontMove, TranslateTransform.XProperty, on ? -5 : 0, on ? 900 : 400);
            Move(_lift, TranslateTransform.YProperty, on ? Lift : 0, ms, ease: ease);
            Move(Halo, OpacityProperty, on ? 0.75 : 0, 300);
            Move(_dim, OpacityProperty, on ? 0 : Rest, 220);
            Move(_ring, OpacityProperty, on ? 1 : 0, beside ? 0 : 160);
            if (on) Move(_ringMove, TranslateTransform.XProperty, 0, beside ? 300 : 0, from: from, ease: Gently);
            if (on) Move(_sheenMove, TranslateTransform.XProperty, CardWidth + 120, 900, 120, from: -320);
        }

        // ---- While it is moved ----

        private readonly Border _left = Arrow("M14.5 5.5L8 12 14.5 18.5", HorizontalAlignment.Left), _right = Arrow("M9.5 5.5L16 12 9.5 18.5", HorizontalAlignment.Right);
        /// <summary>What the order of the home page calls it.</summary>
        public required string Id { get; init; }

        private static Border Arrow(string shape, HorizontalAlignment side)
        {
            var mark = MenuIcons.Draw(shape, 26, Ui.OnAccent, 2.8);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(23), Background = Ui.Accent, Child = mark, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-29, 0, -29, 0), Opacity = 0, IsHitTestVisible = false };
        }

        /// <summary>Picked up: larger, with arrows to the sides it can go.</summary>
        public void Hold(bool on, bool left, bool right)
        {
            _ring.BorderBrush = on ? Ui.Accent : Light.Brush;
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Move(_scale, p, on ? 1.16 : _on ? Lit : 1, 240);
            Move(_left, OpacityProperty, on && left ? 1 : 0, 160);
            Move(_right, OpacityProperty, on && right ? 1 : 0, 160);
        }

        /// <summary>Darker, while another one is moved.</summary>
        public void Aside(bool on) => Move(_dim, OpacityProperty, on ? 0.5 : _on ? 0 : Rest, 220);

        /// <summary>It has a new place, and glides there from where it was.</summary>
        public void Glide(double from) => Move(_slide, TranslateTransform.XProperty, 0, 260, from: from + _slide.X);

        /// <summary>So far from its place, under the pointer.</summary>
        public void Follow(double x)
        {
            _slide.BeginAnimation(TranslateTransform.XProperty, null);
            _slide.X = x;
        }

        /// <summary>In its place at once, should it still be on its way there.</summary>
        public void Stand()
        {
            BeginAnimation(OpacityProperty, null);
            _rise.BeginAnimation(TranslateTransform.YProperty, null);
            (Opacity, _rise.Y) = (1, 0);
        }

        public void Rise(int delay)
        {
            Move(this, OpacityProperty, 1, 420, delay, from: 0);
            Move(_rise, TranslateTransform.YProperty, 0, 620, delay, from: 90);
        }
    }
}
