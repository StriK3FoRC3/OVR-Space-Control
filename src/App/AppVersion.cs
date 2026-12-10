// AppVersion: the one place that holds the app version text (main release version and dev version).
internal static class AppVersion
{
    /// <summary>Main (release) version. Changed only when the user says so.</summary>
    public const string Main = "V1.4.0";
    /// <summary>Dev version on top of Main: V1, V2, V3 ... (+1 after every change). Empty for a release build: only Main shows.</summary>
    public const string Dev = "";
    /// <summary>The text shown in the panel header.</summary>
    public static string Display => Format(Main, Dev);
    /// <summary>Main alone when dev is empty, otherwise "main-dev dev".</summary>
    internal static string Format(string main, string dev) =>
        string.IsNullOrWhiteSpace(dev) ? main : main + "-dev " + dev.Trim();
}
