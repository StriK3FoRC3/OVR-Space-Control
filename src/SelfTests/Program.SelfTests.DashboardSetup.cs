// Program: self-test checks for the dashboard setup retry (DashboardSetup rule: 3 s retry, icon cap) and the live path in MainWindow (a failed setup is retried from the tick).
internal static partial class Program
{
    private static void TestDashboardSetup()
    {
        var rule = new DashboardSetup();
        Check(rule.MayRun(0) && !rule.Failed, "The dashboard setup runs when it has not failed");
        rule.Fail(10000);
        Check(rule.Failed && !rule.MayRun(10000) && !rule.MayRun(12999) && rule.MayRun(13000), "After a failed dashboard setup the retry waits 3000 ms, then runs");
        rule.Fail(13000);
        Check(!rule.MayRun(18999) && rule.MayRun(19000), "A second failure waits 6000 ms");
        rule.Fail(19000);
        Check(rule.WaitMs == 12000 && !rule.MayRun(30999) && rule.MayRun(31000), "A third failure waits 12000 ms");
        rule.Fail(31000);
        rule.Fail(31000);
        rule.Fail(31000);
        Check(rule.WaitMs == DashboardSetup.MaxRetryMs && !rule.MayRun(60999) && rule.MayRun(61000), "The wait stops growing at 30000 ms");
        for (int i = 0; i < 100; i++) rule.Fail(0);
        Check(rule.WaitMs == DashboardSetup.MaxRetryMs, "Many failures keep the wait at the cap");
        rule.Clear();
        Check(!rule.Failed && rule.MayRun(16001) && rule.WaitMs == DashboardSetup.RetryMs, "A worked setup clears the wait and starts the backoff again");

        // The icon is cosmetic: its tries never touch the setup failure, stop at the cap and stop for good once it is set.
        var icon = new DashboardSetup();
        Check(icon.IconMayTry(0), "The first icon try is allowed at once");
        icon.IconTried(false, 0);
        Check(!icon.Failed && icon.MayRun(1), "A failed icon does not make the dashboard setup failed");
        Check(!icon.IconMayTry(2999) && icon.IconMayTry(3000), "After a failed icon the next try waits 3000 ms");
        long at = 3000;
        for (int i = 1; i < DashboardSetup.IconTries; i++, at += 3000)
        {
            Check(icon.IconMayTry(at), $"Icon try {i + 1} of {DashboardSetup.IconTries} is allowed");
            icon.IconTried(false, at);
        }
        Check(icon.IconTriesMade == DashboardSetup.IconTries && !icon.IconMayTry(at + 600000), "Icon tries stop at the cap");
        icon.Reset();
        Check(icon.IconTriesMade == 0 && icon.IconMayTry(0) && !icon.Failed, "Reset starts fresh");
        icon.IconTried(true, 0);
        Check(icon.IconIsSet && !icon.IconMayTry(100000), "A set icon is not tried again");
        icon.Fail(5);
        icon.Reset();
        Check(!icon.Failed && icon.MayRun(5) && !icon.IconIsSet, "Reset clears the failure and the icon state");

        // Live path: the first setup fails, a tick before 3 s does not retry, a tick after 3 s does.
        using var window = new MainWindow(connectOnShow: false);
        int calls = 0;
        bool failing = true;
        window.CreateDashboardForTest = () =>
        {
            calls++;
            if (failing) throw new InvalidOperationException("Create SteamVR dashboard failed (test).");
        };
        window.SetReadyTextsForTest("Play space is already at its original position.");
        window.TryCreateDashboardForTest(1000);
        Check(calls == 1 && !window.DashboardAvailableNow && window.ReadyTextsForTest().Ready.Contains("failed (test)"), "A failed dashboard setup leaves the dashboard unavailable and shows the message");
        window.RetryDashboardSetupForTest(3999);
        Check(calls == 1, "A tick before 3 s does not retry the dashboard setup");
        window.RetryDashboardSetupForTest(4000);
        Check(calls == 2 && !window.DashboardAvailableNow, "A tick at 3 s retries; a second failure leaves it unavailable");
        window.RetryDashboardSetupForTest(9999);
        Check(calls == 2, "The wait grows to 6 s after the second failure");
        // A ready text set between two failures is the one to put back, not the older one.
        window.SetReadyTextsForTest("Newer ready text.");
        window.RetryDashboardSetupForTest(10000);
        Check(calls == 3 && !window.DashboardAvailableNow && window.ReadyTextsForTest().Ready.Contains("failed (test)"), "A third failure shows the message again");
        window.RetryDashboardSetupForTest(21999);
        Check(calls == 3, "The wait grows to 12 s after the third failure");
        failing = false;
        window.RetryDashboardSetupForTest(22000);
        var texts = window.ReadyTextsForTest();
        Check(calls == 4 && window.DashboardAvailableNow && texts.Ready == "Newer ready text." && texts.Status == texts.Ready,
            "A worked retry makes the dashboard available and puts the newest ready text back");
        window.RetryDashboardSetupForTest(40000);
        Check(calls == 4, "No retry once the dashboard is available");
        window.DisconnectForTest();
        failing = true;
        window.TryCreateDashboardForTest(50000);
        window.RetryDashboardSetupForTest(50500);
        Check(calls == 5 && !window.DashboardAvailableNow, "A disconnect clears the retry state: the next connection starts fresh");
        // Not covered here: that TickCore calls RetryDashboardSetup (the test window has no SteamVR, so TickCore returns before it).
    }
}
