// Main window: the wrist menu's info bar (time and coordinates above the menu) per tick: what it shows, when its picture is made again, where it sits.
using System.Numerics;

internal sealed partial class MainWindow
{
    private readonly WristInfoBarGate wristInfoGate = new();
    private InfoBarLayout? wristInfoLayout;
    private OpenVr? wristInfoOwner;
    private (bool, bool, long, Vector3, Vector3?) wristInfoInputs;
    private InfoBarTexts wristInfoTexts;
    private byte[]? wristInfoPixels;

    /// <summary>
    /// Called while the wrist menu is shown, after the panel. Shows the bar over the panel when Show time and/or Show coordinates is on (hidden otherwise, in the same tick);
    /// its picture is drawn again only when the gate says so. The coordinates are the values the header shows (displayedOffset / displayedRotation).
    /// </summary>
    private void UpdateWristInfoBar(OpenVr vr, uint device, Matrix34 relative, float width, int accentShown)
    {
        if (!wristShowTime && !wristShowCoordinates)
        {
            vr.HideWristInfoBar();
            wristInfoGate.Clear();
            wristInfoLitShown = false;
            return;
        }
        if (!ReferenceEquals(wristInfoOwner, vr))
        {
            wristInfoOwner = vr;
            wristInfoGate.Clear();
        }
        // The texts are built again only when one of their inputs changes (no strings made per tick while nothing changes).
        var now = WristInfoBar.Clock();
        var inputs = (wristShowTime, wristShowCoordinates, now.Ticks / TimeSpan.TicksPerMinute, displayedOffset, displayedRotation);
        if (inputs != wristInfoInputs)
        {
            wristInfoInputs = inputs;
            wristInfoTexts = WristInfoBar.Texts(wristShowTime, wristShowCoordinates, now, displayedOffset, displayedRotation);
        }
        var texts = wristInfoTexts;
        int textureWidth = wristLayout.TextureWidth;
        wristInfoLitShown = animatePatterns; // the bar's lit pattern moves with the pattern clock
        long patternTime = animatePatterns ? LitPattern.Time : 0;
        byte[]? image = null;
        if (wristInfoGate.Due(texts, accentShown, textureWidth, AppClock.Ms, patternTime) || wristInfoLayout is null)
        {
            wristInfoLayout = WristInfoBar.Layout(texts, textureWidth);
            image = wristInfoPixels = WristInfoBar.Render(wristInfoLayout, WristInfoBar.UploadSizeFor(wristInfoLayout, wristLayout), wristInfoPixels); // the vr call below does not keep it
        }
        var upload = WristInfoBar.UploadSizeFor(wristInfoLayout, wristLayout);
        float barWidth = width * wristInfoLayout.Width / textureWidth;
        float barHeight = WristInfoBar.HeightMetres(barWidth, upload);
        vr.ShowWristInfoBar(device, WristInfoBar.PoseAbove(relative, width, WristMenu.HeightFor(width, wristLayout), barHeight, textureWidth), barWidth, image, upload);
    }
}
