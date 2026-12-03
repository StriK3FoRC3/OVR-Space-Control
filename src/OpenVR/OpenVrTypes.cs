// OpenVR native structs shared outside OpenVr: DigitalAction, TrackedPose.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct DigitalAction
{
    [FieldOffset(0)] public byte Active;
    [FieldOffset(8)] public ulong Origin;
    [FieldOffset(16)] public byte Pressed;
    [FieldOffset(17)] public byte Changed;
    public readonly bool Held => Active != 0 && Pressed != 0;
    public readonly bool JustPressed => Held && Changed != 0;
}

[StructLayout(LayoutKind.Explicit, Size = 80)]
internal struct TrackedPose
{
    [FieldOffset(0)] public Matrix34 Matrix;
    [FieldOffset(72)] public int TrackingResult;
    [FieldOffset(76)] public byte Valid;
    [FieldOffset(77)] public byte Connected;
    public readonly bool Tracked => Valid != 0 && Connected != 0 && TrackingResult == 200;
}
