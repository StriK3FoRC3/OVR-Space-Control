// OpenVr (partial): the headset frame counter for the frame pump (safe to call from a background thread).
internal sealed unsafe partial class OpenVr
{
    /// <summary>Taken by <see cref="TryReadFrameCounter"/> and by Dispose, so the interface is never called while it is shut down.</summary>
    private readonly object frameCounterLock = new();
    private bool frameCounterClosed;

    /// <summary>
    /// IVRSystem::GetTimeSinceLastVsync(float* pfSecondsSinceLastVsync, uint64_t* pulFrameCounter): the compositor's frame counter. False when there is no vsync data
    /// or the object is disposed. May run on any thread; the lock is held only for the one native call.
    /// </summary>
    public bool TryReadFrameCounter(out ulong frame)
    {
        frame = 0;
        lock (frameCounterLock)
        {
            if (frameCounterClosed || system == 0) return false;
            float seconds;
            ulong counter;
            // Slot 6. Evidence: Valve's headers/openvr_capi.h (ValveSoftware/openvr master) has IVRSystem_Version = "IVRSystem_026" and VR_IVRSystem_FnTable in call order:
            // 0 GetRecommendedRenderTargetSize, 1 GetProjectionMatrix, 2 GetProjectionRaw, 3 ComputeDistortion, 4 ComputeDistortionSet, 5 GetEyeToHeadTransform,
            // 6 GetTimeSinceLastVsync, 7 GetD3D9AdapterIndex, 8 GetDXGIOutputInfo, 9 GetOutputDevice, 10 IsDisplayOnDesktop, 11 SetDisplayVisibility, 12 GetDeviceToAbsoluteTrackingPose.
            // The same count gives the 8 and 12 this code already uses (GetDXGIOutputInfo, GetDeviceToAbsoluteTrackingPose) and 18/20/21 (controller index, device class, connected).
            // Signature in the header: bool (*GetTimeSinceLastVsync)(float*, uint64_t*) (a C++ bool is one byte).
            bool ok = ((delegate* unmanaged<float*, ulong*, byte>)Slot(system, 6))(&seconds, &counter) != 0;
            if (!ok) return false;
            frame = counter;
            return true;
        }
    }

    /// <summary>Called first in Dispose: waits for a running frame counter read, then makes later reads return false.</summary>
    private void CloseFrameCounter()
    {
        lock (frameCounterLock) frameCounterClosed = true;
    }
}
