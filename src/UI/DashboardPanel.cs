// Dashboard panel core: size, destructive-hover registry, color channel maths, mode and teleport tab lists, bitmap fields.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel : IDisposable
{
    public const int Width = 1132, Height = 780;
    /// <summary>Buttons whose hover is red; their label is redrawn in white on top of the red.</summary>
    private static readonly HashSet<Rectangle> destructiveTargets = [];

    /// <summary>The buttons that throw something away (their tile turns red on hover): Delete, its confirmation, Reset settings and its confirmation, Discard, Uninstall driver.</summary>
    internal static bool IsDestructive(DashboardAction action) => action is DashboardAction.DeletePattern or DashboardAction.ConfirmDelete or DashboardAction.WristResetSettings
        or DashboardAction.WristResetConfirm or DashboardAction.DiscardChanges or DashboardAction.DriverRemove;

    /// <summary>The tiles that turn red on hover in the last Render (self-tests).</summary>
    internal static IReadOnlyCollection<Rectangle> DestructiveTargetsForTest => destructiveTargets;
    // What a destructive button shows (icon and label); redrawn on top of the red hover fill.
    private static readonly Dictionary<Rectangle, Action<Graphics>> destructiveContent = [];
    public const int TransparencyChannel = 3;
    public const int SizeChannel = 4;
    public const int ColorChannelCount = 5;
    public const int MinCenterSize = 25, MaxCenterSize = 200;
    public const int ColorChannelValues = 256;
    internal static DashboardAction CenterChannelAction(int channel, float x)
    {
        var bounds = ColorChannel(channel);
        int max = channel switch
        {
            TransparencyChannel => 100,
            SizeChannel => MaxCenterSize - MinCenterSize,
            _ => 255
        };
        int value = Math.Clamp((int)MathF.Round((x - bounds.Left) * max / (bounds.Width - 1)), 0, max);
        return DashboardAction.CenterColorChannel + channel * ColorChannelValues + value;
    }

    /// <summary>One size for all button text, stepper values and control labels; never shrunk to fit.</summary>
    internal const int ControlTextSize = 20;
    /// <summary>The custom-pattern point table is a dense data grid: headers, cells and row numbers share this size.</summary>
    private const int TableTextSize = 17;
    // The top tabs; Gimmicks (last) has no mode: it is a view like Settings.
    private static readonly (string Label, TeleportMode? Mode, DashboardAction Action)[] Modes =
    [
        ("Space Drag", TeleportMode.SpaceDrag, DashboardAction.SpaceDrag),
        ("3D Space Drag", TeleportMode.SpaceDrag3D, DashboardAction.ControllerTurn),
        ("Flight Mode", TeleportMode.Flight, DashboardAction.Fly),
        ("Teleport", TeleportMode.Teleport, DashboardAction.Normal),
        ("Gimmicks", null, DashboardAction.Gimmicks)
    ];
    private const int TeleportTabIndex = 3, GimmicksTabIndex = 4;
    private static readonly (string Label, TeleportMode Mode, DashboardAction Action)[] TeleportModes =
    [
        ("Single Teleport", TeleportMode.Teleport, DashboardAction.Normal),
        ("Circle Teleport", TeleportMode.Circle, DashboardAction.Circle),
        ("Sweep Teleport", TeleportMode.Sweep, DashboardAction.Sweep),
        ("Custom Patterns", TeleportMode.Custom, DashboardAction.Custom)
    ];
    internal static bool IsTeleportCategory(TeleportMode mode) =>
        mode is TeleportMode.Teleport or TeleportMode.Circle or TeleportMode.Sweep or TeleportMode.Custom;
    public const int PatternsPerPage = 3;
    /// <summary>True while the Gimmicks page is shown (Settings, being the other view, wins if both were somehow set).</summary>
    private static bool GimmicksShown(PanelState state) => state.GimmicksOpen && !state.SettingsOpen && !state.InfoOpen;
    private readonly Bitmap logo = LoadLogo();
    /// <summary>The logo file; a missing or unreadable one gives a 1 x 1 transparent picture (and a log line) instead of stopping the app at start.</summary>
    private static Bitmap LoadLogo()
    {
        try { return new Bitmap(InterfaceStyle.LogoPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
        {
            DebugLog.Error("The logo file could not be loaded", ex);
            return new Bitmap(1, 1, PixelFormat.Format32bppArgb);
        }
    }
    private readonly Bitmap vrFrame = new(Width, Height, PixelFormat.Format32bppArgb);
    private readonly byte[] pixels = new byte[Width * Height * 4];
    public Bitmap Frame { get; } = new(Width, Height, PixelFormat.Format32bppArgb);

}
