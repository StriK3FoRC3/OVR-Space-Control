// OpenVr: the Swing gimmick's 3D rope, three line overlays (the top bar and two ropes) and the headset's frame time that leads them.
using System.Numerics;

internal sealed unsafe partial class OpenVr
{
    private readonly ulong[] ropeLines = new ulong[3];
    private readonly bool[] ropeShown = new bool[3];
    private readonly float[] ropeLengths = new float[3];
    private Color ropeColor;
    private bool ropeCreateFailed;
    private float frameSeconds;

    /// <summary>One frame of the headset (s), read once; 1/90 when SteamVR gives no plausible refresh rate.</summary>
    public float FrameSeconds
    {
        get
        {
            if (frameSeconds > 0) return frameSeconds;
            int error = 0;
            float frequency = ((delegate* unmanaged<uint, int, int*, float>)Slot(system, 23))(0, 2002, &error); // Prop_DisplayFrequency
            return frameSeconds = error == 0 && frequency is >= 30 and <= 1000 ? 1 / frequency : 1f / 90;
        }
    }

    /// <summary>Shows the rope's lines (standing coordinates), turned toward the eye; null hides them. A create that failed is tried again after the next hide.</summary>
    public void ShowSwingRope(((Vector3 From, Vector3 To)[] Lines, Vector3 Eye)? rope, Color color)
    {
        if (rope is null) ropeCreateFailed = false;
        for (int i = 0; i < ropeLines.Length; i++)
        {
            var quad = rope is { } shown ? Swing.RopeQuad(shown.Lines[i].From, shown.Lines[i].To, shown.Eye) : null;
            if (quad is { } line && ropeLines[i] == 0 && !ropeCreateFailed) CreateRopeLine(i, color);
            if (ropeLines[i] == 0) continue;
            if (quad is { } placed)
            {
                if (!(MathF.Abs(placed.Length - ropeLengths[i]) < .001f))
                {
                    Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 18))(ropeLines[i], placed.Length / Swing.RopeThickness), "Set swing rope aspect");
                    Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(ropeLines[i], placed.Length), "Size swing rope");
                    ropeLengths[i] = placed.Length;
                }
                SetAimPose(ropeLines[i], placed.Pose);
            }
            SetAimVisible(ropeLines[i], ref ropeShown[i], quad is not null);
        }
        if (color != ropeColor && rope is not null)
        {
            foreach (ulong line in ropeLines) if (line != 0) Tint(line, color);
            ropeColor = color;
        }
    }

    private void CreateRopeLine(int index, Color color)
    {
        bool customFailed = customGuideCreateFailed; // the shared helper marks the custom guide as failed; the rope keeps its own mark
        ropeLines[index] = TryCreateGuideOverlay($".swing-rope-{index}", $"Swing rope {index + 1}", created =>
        {
            UploadAimTexture(created, [255, 255, 255, 255], 1, 1);
            Tint(created, color);
        });
        customGuideCreateFailed = customFailed;
        ropeCreateFailed = ropeLines[index] == 0;
        (ropeShown[index], ropeLengths[index]) = (false, float.NaN);
    }

    private void DisposeSwingRope()
    {
        foreach (ulong line in ropeLines) DestroyOverlay(line);
        Array.Clear(ropeLines);
    }
}
