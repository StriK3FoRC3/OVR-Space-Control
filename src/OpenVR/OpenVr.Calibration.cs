// OpenVR play-space calibration: read, commit, preview.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe partial class OpenVr
{

    public CalibrationSnapshot ReadCalibration()
    {
        ((delegate* unmanaged<void>)Slot(setup, 1))(); // Refresh the working copy from the live room.
        Matrix34 origin = default;
        if (((delegate* unmanaged<Matrix34*, byte>)Slot(setup, 7))(&origin) == 0)
            throw new InvalidOperationException($"SteamVR did not provide a standing tracking origin (calibration {Calibration}).");
        var readBounds = (delegate* unmanaged<Vector3*, uint*, byte>)Slot(setup, 4);
        uint count = 0;
        // Some runtimes report an insufficient buffer while still returning the required count.
        bool sizeRead = readBounds(null, &count) != 0;
        if ((!sizeRead && count == 0) || count > 4096)
            throw new InvalidOperationException("SteamVR did not provide readable chaperone bounds.");
        var corners = new Vector3[count * 4];
        if (count != 0)
        {
            uint capacity = count;
            fixed (Vector3* points = corners)
                if (readBounds(points, &capacity) == 0 || capacity != count)
                    throw new InvalidOperationException("SteamVR chaperone bounds changed while reading.");
        }
        Matrix34 seated = default;
        bool hasSeatedOrigin = ((delegate* unmanaged<Matrix34*, byte>)Slot(setup, 6))(&seated) != 0;
        return new(origin, corners, hasSeatedOrigin ? seated : null);
    }

    public void CommitCalibration(CalibrationSnapshot snapshot)
    {
        SetWorkingCalibration(snapshot);
        if (((delegate* unmanaged<int, byte>)Slot(setup, 0))(1) == 0) // Live chaperone
            throw new InvalidOperationException("SteamVR rejected the play-space reset.");
    }

    public void ShowPlaySpacePreview(CalibrationSnapshot snapshot)
    {
        SetWorkingCalibration(snapshot);
        ((delegate* unmanaged<void>)Slot(setup, (int)ChaperoneSetupSlot.ShowWorkingSetPreview))();
    }

    public void HidePlaySpacePreview()
    {
        ((delegate* unmanaged<void>)Slot(setup, (int)ChaperoneSetupSlot.HideWorkingSetPreview))();
        ((delegate* unmanaged<void>)Slot(setup, 1))(); // RevertWorkingCopy
    }

    private void SetWorkingCalibration(CalibrationSnapshot snapshot)
    {
        Matrix34 origin = snapshot.Origin;
        ((delegate* unmanaged<Matrix34*, void>)Slot(setup, 12))(&origin);
        if (snapshot.SeatedOrigin is Matrix34 seated)
            ((delegate* unmanaged<Matrix34*, void>)Slot(setup, 11))(&seated);
        if (snapshot.Corners.Length > 0)
        {
            fixed (Vector3* points = snapshot.Corners)
                ((delegate* unmanaged<Vector3*, uint, void>)Slot(setup, 9))(points, (uint)snapshot.Corners.Length / 4);
        }
    }
}
