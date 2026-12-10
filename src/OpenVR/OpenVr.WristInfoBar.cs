// OpenVR overlay of the wrist menu's info bar (time, coordinates): one overlay with its own shared texture, no input.
using System.Numerics;

internal sealed unsafe partial class OpenVr
{
    private ulong wristInfoBar;
    private DashboardTexture? wristInfoBarTexture;
    private long nextWristInfoBarTextureTry;
    private bool wristInfoBarVisible, wristInfoBarLoaded;
    private float wristInfoBarWidth = float.NaN;
    private uint wristInfoBarDevice = uint.MaxValue;
    private Matrix34 wristInfoBarPose;

    /// <summary>
    /// The info bar over the wrist menu. <paramref name="rgba"/> (of <paramref name="upload"/> size) is sent only when the picture changed; width and pose just move.
    /// A null pose hides it. It takes the panel's opacity (<see cref="SetWristOpacity"/>).
    /// </summary>
    public void ShowWristInfoBar(uint device, Matrix34? relative, float width, byte[]? rgba, Size upload)
    {
        if (relative is not Matrix34 pose)
        {
            HideWristInfoBar();
            return;
        }
        if (wristInfoBar == 0)
        {
            wristInfoBar = CreateOrderedOverlay(".wrist-info", "Wrist menu info bar", 0, true);
        }
        if (rgba is not null)
        {
            if (!TrySubmitWristTexture(ref wristInfoBarTexture, ref nextWristInfoBarTextureTry, wristInfoBar, rgba, upload.Width, upload.Height))
                UploadAimTexture(wristInfoBar, rgba, (uint)upload.Width, (uint)upload.Height);
            wristInfoBarLoaded = true;
        }
        if (!wristInfoBarLoaded)
        {
            SetAimVisible(wristInfoBar, ref wristInfoBarVisible, false); // never show an empty overlay
            return;
        }
        if (width != wristInfoBarWidth)
        {
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristInfoBar, width), "Size wrist menu info bar");
            wristInfoBarWidth = width;
        }
        if (device != wristInfoBarDevice || pose != wristInfoBarPose)
        {
            Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(wristInfoBar, device, &pose), "Place wrist menu info bar");
            wristInfoBarDevice = device;
            wristInfoBarPose = pose;
        }
        SetAimVisible(wristInfoBar, ref wristInfoBarVisible, true);
    }

    public void HideWristInfoBar()
    {
        if (wristInfoBar != 0) SetAimVisible(wristInfoBar, ref wristInfoBarVisible, false);
    }

    private void DisposeWristInfoBar()
    {
        wristInfoBarTexture?.Dispose();
        if (wristInfoBar != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wristInfoBar);
    }
}
