// Main window: the frame pump. A background thread watches the headset's frame counter and posts one Tick per frame; the WinForms timer is the fallback.
using System.Runtime.InteropServices;

internal sealed partial class MainWindow
{
    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint timeBeginPeriod(uint milliseconds);
    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint timeEndPeriod(uint milliseconds);

    private readonly FramePostGate framePostGate = new();
    private volatile bool framePumpStop;
    private volatile OpenVr? frameSource;
    private Thread? framePumpThread;
    /// <summary>When the last frame-synced tick started, then when it ended (UI thread only).</summary>
    private long lastFrameTickMs;
    private long frameTicks, timerTicks;

    /// <summary>The OpenVR instance the pump reads frames from; null while SteamVR is not connected. Set on connect, cleared before the instance is disposed.</summary>
    private void SetFrameSource(OpenVr? source) => frameSource = source;

    private void EnsureFramePump()
    {
        if (framePumpThread is not null || closing) return;
        framePumpStop = false;
        framePumpThread = new Thread(FramePumpLoop) { IsBackground = true, Name = "OVR frame sync", Priority = ThreadPriority.AboveNormal };
        framePumpThread.Start();
    }

    /// <summary>Stops the pump (window closing); call before the OpenVr object is disposed. A short join: it is a background thread, so it never keeps the process alive.</summary>
    private void StopFramePump()
    {
        framePumpStop = true;
        frameSource = null;
        var thread = framePumpThread;
        framePumpThread = null;
        if (thread is not null && thread.IsAlive && Thread.CurrentThread != thread) thread.Join(250);
    }

    private void FramePumpLoop()
    {
        timeBeginPeriod(1);
        try
        {
            OpenVr? seen = null;
            ulong last = FrameSync.NoFrame;
            while (!framePumpStop)
            {
                var source = frameSource;
                if (source is null || !source.TryReadFrameCounter(out ulong frame))
                {
                    seen = null;
                    Thread.Sleep(50);
                    continue;
                }
                if (!ReferenceEquals(source, seen)) (seen, last) = (source, FrameSync.NoFrame);
                if (FrameSync.FrameAdvanced(last, frame))
                {
                    last = frame;
                    PostFrameTick();
                }
                Thread.Sleep(1);
            }
        }
        catch (Exception exception)
        {
            // Never let the pump kill the app; the timer keeps the app running.
            try { DebugLog.ErrorLimited("Frame pump stopped", exception); } catch { }
        }
        finally { timeEndPeriod(1); }
    }

    /// <summary>Called on the pump thread: asks the UI thread for one tick, unless one is already waiting or running.</summary>
    private void PostFrameTick()
    {
        if (!framePostGate.TryEnter()) return;
        bool posted = false;
        try
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(FrameTick);
            posted = true;
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
        finally { if (!posted) framePostGate.Exit(); }
    }

    /// <summary>UI thread: one frame-synced tick. The gate is freed when it is done, so a slow tick skips a frame instead of queueing one.</summary>
    private void FrameTick()
    {
        try
        {
            lastFrameTickMs = AppClock.Ms;
            frameTicks++;
            if (!closing) Run(Tick, flush: true);
        }
        finally
        {
            // Stamped again at the end: after a slow tick (over 25 ms) the waiting fallback timer must not run a second tick right behind this one.
            lastFrameTickMs = AppClock.Ms;
            framePostGate.Exit();
        }
    }

    /// <summary>The WinForms timer: only runs a tick when no frame tick ran lately (frames stalled, headset off, or SteamVR not connected).</summary>
    private void TimerTick()
    {
        if (!FrameSync.TimerShouldRun(AppClock.Ms, lastFrameTickMs)) return;
        timerTicks++;
        Run(Tick, flush: true);
    }
}
