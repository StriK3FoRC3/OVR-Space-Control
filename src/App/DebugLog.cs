// DebugLog and LogExport: log files and scrubbing.
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Optional debug log (Settings > Debug): appended to logs\debug.log next to the app's settings, rotated at about 5 MB.
/// Every call is a single flag check while logging is off.
/// </summary>
internal static class DebugLog
{
    public const long DefaultMaxBytes = 5L * 1024 * 1024;
    private static readonly object gate = new();
    private static volatile bool enabled;
    private static string folder = Path.Combine(AppContext.BaseDirectory, "logs");
    private static long maxBytes = DefaultMaxBytes, size = -1;

    public static bool Enabled => enabled;
    public static string FilePath => Path.Combine(folder, "debug.log");
    public static string OldFilePath => Path.Combine(folder, "debug.old.log");

    public static void SetEnabled(bool on)
    {
        if (enabled == on) return;
        enabled = on;
        if (on) Write("Log", "Debug logging enabled");
    }

    /// <summary>Points the log somewhere else with its own rotation size (self-test only).</summary>
    internal static void Configure(string logFolder, long rotateAt)
    {
        lock (gate) { folder = logFolder; maxBytes = rotateAt; size = -1; }
    }

    public static void Write(string area, string message)
    {
        if (!enabled) return;
        Append($"{DateTime.Now:yyyy-MM-ddTHH:mm:ss.fffzzz} [{area}] {message}{Environment.NewLine}");
    }

    public static void Error(string what, Exception exception)
    {
        if (enabled) Write("Error", $"{what}: {exception}");
    }

    public const long CrashMaxBytes = 256 * 1024;
    private static readonly object crashGate = new();
    public static string CrashFilePath => Path.Combine(folder, "crash.log");

    /// <summary>
    /// A fatal error (the app is closing or did not start): always appended to logs\crash.log, also while debug logging is off. The text goes through the log export's
    /// scrubbing (Windows user name, profile folder). The file starts over when it is bigger than 256 KB. Never throws.
    /// </summary>
    public static void Fatal(string what, Exception exception)
    {
        bool locked = false;
        try
        {
            locked = Monitor.TryEnter(crashGate, 2000);
            if (!locked) return;
            string text = $"{DateTime.Now:yyyy-MM-ddTHH:mm:ss.fffzzz} [Fatal] {what}: {exception}{Environment.NewLine}";
            try
            {
                var (user, profiles) = LogExport.CurrentUser();
                text = LogExport.Scrub(text, user, profiles, [Environment.MachineName]);
            }
            catch (Exception) { text = $"{DateTime.Now:yyyy-MM-ddTHH:mm:ss.fffzzz} [Fatal] {what}: {exception.GetType().FullName} (details left out: the text could not be scrubbed){Environment.NewLine}"; }
            string path = CrashFilePath;
            Directory.CreateDirectory(folder);
            bool startOver = File.Exists(path) && new FileInfo(path).Length > CrashMaxBytes;
            using var stream = new FileStream(path, startOver ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            stream.Write(Encoding.UTF8.GetBytes(text));
        }
        catch (Exception) { } // a crash log must never cause a second crash
        finally { if (locked) Monitor.Exit(crashGate); }
    }

    private static readonly Dictionary<string, (long At, int Skipped)> limitedErrors = [];

    /// <summary>For errors that can repeat every tick: the same error is written again only after 5 seconds, with a count of the skipped ones. Every error has its own timer, so alternating errors do not flood the log.</summary>
    public static void ErrorLimited(string what, Exception exception)
    {
        if (!enabled) return;
        string key = $"{what}|{exception.GetType().Name}|{exception.Message}";
        long now = AppClock.Ms;
        int skipped;
        lock (gate)
        {
            if (limitedErrors.TryGetValue(key, out var last))
            {
                if (now - last.At < 5000) { limitedErrors[key] = (last.At, last.Skipped + 1); return; }
                skipped = last.Skipped;
            }
            else
            {
                // Messages can hold changing text: forget the old keys instead of growing forever.
                if (limitedErrors.Count >= 64) limitedErrors.Clear();
                skipped = 0;
            }
            limitedErrors[key] = (now, 0);
        }
        if (skipped > 0) Write("Error", $"{skipped} identical error(s) skipped");
        Write("Error", $"{what}: {exception}");
    }

    /// <summary>Appends already formatted text (a multi-line snapshot) under one timestamped heading.</summary>
    public static void Block(string area, string heading, string text)
    {
        if (!enabled) return;
        Append($"{DateTime.Now:yyyy-MM-ddTHH:mm:ss.fffzzz} [{area}] {heading}{Environment.NewLine}{text.TrimEnd()}{Environment.NewLine}");
    }

    private static void Append(string line)
    {
        // A log must never take the app down: any file problem just drops the line.
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(folder);
                string path = FilePath;
                if (size < 0) size = File.Exists(path) ? new FileInfo(path).Length : 0;
                byte[] bytes = Encoding.UTF8.GetBytes(line);
                if (size > 0 && size + bytes.Length > maxBytes)
                {
                    File.Move(path, OldFilePath, overwrite: true);
                    size = 0;
                }
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.Write(bytes);
                size += bytes.Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { size = -1; }
    }
}

/// <summary>Builds the "Export logs" zip and removes the Windows user name from everything text in it.</summary>
internal static class LogExport
{
    public const long SteamLogLimit = 5L * 1024 * 1024;
    private const string Placeholder = "<user>";
    private const int RecentClientLogs = 3;

    /// <summary>The user's name and profile folder (also its 8.3 short form) as they may appear in logs.</summary>
    public static (string User, string[] Profiles) CurrentUser()
    {
        var profiles = new List<string>();
        foreach (string? raw in new[] { Environment.GetEnvironmentVariable("USERPROFILE"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string profile = Path.TrimEndingDirectorySeparator(raw);
            if (!profiles.Contains(profile, StringComparer.OrdinalIgnoreCase)) profiles.Add(profile);
            string shortName = ShortPath(profile);
            if (shortName.Length > 0 && !profiles.Contains(shortName, StringComparer.OrdinalIgnoreCase)) profiles.Add(shortName);
        }
        return (Environment.UserName, [.. profiles]);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
    private static extern uint GetShortPathName(string path, char[]? buffer, uint size);

    private static string ShortPath(string path)
    {
        try
        {
            var buffer = new char[1024];
            uint length = GetShortPathName(path, buffer, (uint)buffer.Length);
            return length > 0 && length < buffer.Length ? new string(buffer, 0, (int)length) : "";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return ""; }
    }

    /// <summary>This PC's names (NetBIOS and DNS host name), removed from the export as &lt;computer&gt;.</summary>
    public static string[] ComputerNames()
    {
        var names = new List<string> { Environment.MachineName };
        try { names.Add(System.Net.Dns.GetHostName()); }
        catch (System.Net.Sockets.SocketException) { }
        return [.. names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The Steam login and display name Steam keeps in the registry; only used to remove them from the export.</summary>
    public static string[] SteamAccountNames()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return [.. new[] { "AutoLoginUser", "LastGameNameUsed" }.Select(value => (key?.GetValue(value) as string)?.Trim())
                .Where(name => !string.IsNullOrEmpty(name) && name.Length <= 64).Select(name => name!)];
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return []; }
    }

    private const RegexOptions Ignore = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // C:\Users\<someone else> (the current user's profile is already gone by then); the shared folders stay.
    private static readonly Regex OtherUserFolder = new(@"(?<prefix>(?<![A-Za-z])[A-Za-z]:[\\/]+Users[\\/]+)(?!(?:Public|Default|Default User|All Users)(?![^\\/""'\r\n]))(?:[^\\/""'\r\n<>:|?*]+(?=[\\/])|[^\\/""'\s<>:|?*,;]+)", Ignore);
    private static readonly Regex OneDriveOrganization = new(@"(?<prefix>OneDrive - )[^\\/""'\r\n<>:|?*]+(?=[\\/""'])", Ignore);
    private static readonly Regex Email = new(@"(?<![\w.+-])[\w.+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}(?![\w-])", Ignore);
    private static readonly Regex SteamId64 = new(@"(?<!\d)7656119\d{10}(?!\d)");
    private static readonly Regex SteamId3 = new(@"\[U:1:\d+\]");
    private static readonly Regex SteamId2 = new(@"\bSTEAM_[0-5]:[01]:\d+");
    private static readonly Regex MacAddress = new(@"(?<![0-9A-Fa-f:-])[0-9A-Fa-f]{2}([:-])(?:[0-9A-Fa-f]{2}\1){4}[0-9A-Fa-f]{2}(?![0-9A-Fa-f:-])");
    private static readonly Regex LighthouseSerial = new(@"\bLH[BR]-[0-9A-F]{8}\b", Ignore);
    private static readonly Regex SerialNumberLine = new(@"serial number '([^'\r\n]{5,64})'", Ignore);
    private static readonly Regex IpV6 = new(@"(?<![\w:.])[0-9A-Fa-f]{0,4}(?::[0-9A-Fa-f]{0,4}){2,7}(?![\w:.])");
    private static readonly Regex IpV4 = new(@"(?<![\d.])(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})(?!\d|\.\d)");

    /// <summary>
    /// Replaces the profile folder and the user name (any case, also as escaped, slashed or URL-encoded text) with &lt;user&gt;,
    /// and removes other users' folder names, the computer and Steam account names, Steam IDs, e-mail, MAC and IP addresses.
    /// Loopback addresses stay; LAN addresses become &lt;lan-ip&gt; so a log still shows whether a stream is local.
    /// </summary>
    public static string Scrub(string text, string userName, IEnumerable<string> profilePaths, IEnumerable<string>? computerNames = null, IEnumerable<string>? steamAccounts = null, IEnumerable<string>? serials = null)
    {
        var profiles = profilePaths.Where(path => path.Length > 0).ToList();
        foreach (string profile in profiles.OrderByDescending(path => path.Length))
        {
            string slashed = profile.Replace('\\', '/');
            foreach (string form in new[] { profile, profile.Replace("\\", "\\\\"), slashed, profile.Replace("\\", "\\\\").Replace("/", "\\/"), slashed.Replace("/", "\\/"),
                         Uri.EscapeDataString(profile), Uri.EscapeDataString(slashed), slashed.Replace(" ", "%20") }.Distinct())
                text = text.Replace(form, Placeholder, StringComparison.OrdinalIgnoreCase);
        }
        text = Email.Replace(text, "<email>");
        // The profile folder's own name can differ from the account name (name.DOMAIN, an 8.3 short name).
        text = ReplaceNames(text, profiles.Select(Path.GetFileName).Prepend(userName), Placeholder);
        text = ReplaceNames(text, steamAccounts ?? [], "<steam-user>");
        text = ReplaceNames(text, computerNames ?? [], "<computer>");
        text = OtherUserFolder.Replace(text, "${prefix}<other-user>");
        text = OneDriveOrganization.Replace(text, "${prefix}<organization>");
        text = SteamId64.Replace(text, "<steamid>");
        text = SteamId3.Replace(text, "[U:1:<steamid>]");
        text = SteamId2.Replace(text, "STEAM_<steamid>");
        text = MacAddress.Replace(text, "<mac>");
        text = ReplaceNames(text, serials ?? [], "<serial>");
        text = LighthouseSerial.Replace(text, m => m.Value[..4] + "<serial>");
        text = IpV6.Replace(text, match => IPAddress.TryParse(match.Value, out var address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 &&
            !IPAddress.IsLoopback(address) && !address.Equals(IPAddress.IPv6Any) ? "<ip>" : match.Value);
        return IpV4.Replace(text, MaskIpV4);
    }

    private static string MaskIpV4(Match match)
    {
        var octets = new int[4];
        for (int i = 0; i < 4; i++)
            if (!int.TryParse(match.Groups[i + 1].Value, out octets[i]) || octets[i] > 255) return match.Value;
        // Loopback, "any", multicast and broadcast say nothing about the user.
        if (octets[0] is 0 or 127 or >= 224) return match.Value;
        bool lan = octets[0] == 10 || (octets[0] == 172 && octets[1] is >= 16 and <= 31) || (octets[0] == 192 && octets[1] == 168) || (octets[0] == 169 && octets[1] == 254);
        return lan ? "<lan-ip>" : "<ip>";
    }

    /// <summary>Whole-word replacement (not inside a longer word), also of the URL- and JSON-escaped spellings.</summary>
    private static string ReplaceNames(string text, IEnumerable<string?> names, string placeholder)
    {
        // One or two letters would damage ordinary words, and the profile path above already covers the usual places.
        foreach (string name in names.OfType<string>().Where(name => name.Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(name => name.Length))
            foreach (string form in new[] { name, Uri.EscapeDataString(name), name.Replace(' ', '+'), JsonEncodedText.Encode(name).ToString() }.Distinct())
                text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(form)}(?![\p{{L}}\p{{N}}])", placeholder, Ignore);
        return text;
    }

    /// <summary>Device serials a SteamVR log names as "serial number '&lt;id&gt;'", plus the part before the first '_' (the headset id of its controllers).</summary>
    public static string[] FindSerials(string text)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in SerialNumberLine.Matches(text))
        {
            string serial = match.Groups[1].Value;
            found.Add(serial);
            int underscore = serial.IndexOf('_');
            if (underscore >= 5) AddDerived(found, serial[..underscore]);
            // Vive Ultimate Trackers: "NN-<id>" here, plain "<id>" in device paths.
            if (serial.Length >= 8 && char.IsAsciiLetterOrDigit(serial[0]) && char.IsAsciiLetterOrDigit(serial[1]) && serial[2] == '-') AddDerived(found, serial[3..]);
        }
        return [.. found];
    }

    // A derived id without a digit is likely a plain word; scrubbing it would damage the whole export.
    private static void AddDerived(HashSet<string> found, string id)
    {
        if (id.Any(char.IsAsciiDigit)) found.Add(id);
    }

    /// <summary>The leading letters of a serial number and a following '-' (LHR-, VRLINKHMD): the device type, not the unit.</summary>
    public static string MaskSerial(string serial)
    {
        int length = 0;
        while (length < serial.Length && length < 9 && char.IsAsciiLetter(serial[length])) length++;
        if (length < serial.Length && length < 9 && serial[length] == '-') length++;
        if (length < 2) length = Math.Min(4, serial.Length);
        return serial[..length];
    }

    /// <summary>The last <paramref name="limit"/> bytes of a file that another program may still be writing, cut at a line start.</summary>
    public static string ReadTail(string path, long limit)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        bool truncated = stream.Length > limit;
        if (truncated) stream.Seek(-limit, SeekOrigin.End);
        var bytes = new byte[Math.Min(stream.Length, limit)];
        int read = 0;
        while (read < bytes.Length)
        {
            int count = stream.Read(bytes, read, bytes.Length - read);
            if (count == 0) break;
            read += count;
        }
        string text = Encoding.UTF8.GetString(bytes, 0, read);
        if (!truncated) return text;
        int firstLine = text.IndexOf('\n');
        return $"[OVR Space Control: only the last {limit / 1024 / 1024} MB of this file are included]{Environment.NewLine}{(firstLine >= 0 ? text[(firstLine + 1)..] : text)}";
    }

    private static string? SteamLogFolder()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            // Only a local drive path: no network share (\\server\...) or device path (\\?\..., \\.\...).
            if (key?.GetValue("SteamPath") is not string steam || steam.Length > 260 || !Path.IsPathFullyQualified(steam) || steam.StartsWith(@"\\") || steam.StartsWith("//")) return null;
            string full = Path.GetFullPath(steam);
            if (full.Length < 3 || !char.IsAsciiLetter(full[0]) || full[1] != ':') return null;
            string logs = Path.Combine(full, "logs");
            return Directory.Exists(logs) ? logs : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException) { return null; }
    }

    /// <summary>Folders where the driver may have written 3d-drag-trace.csv: next to the app, and beside each registered copy of the driver.</summary>
    private static IEnumerable<string> TraceFolders(IEnumerable<string> driverFolders)
    {
        yield return AppContext.BaseDirectory;
        // The driver writes it five folder levels above its DLL (driver\bin\win64\<dll>), two above the driver folder itself.
        foreach (string driver in driverFolders)
            yield return Path.GetFullPath(Path.Combine(driver, "..", ".."));
    }

    public static string DestinationFileName(DateTime now) => $"OVR Space Control logs {now:yyyy-MM-dd HHmmss}.zip";

    /// <summary>Writes the zip to the Desktop (via a .tmp file so a half-written zip never shows up) and returns its path.</summary>
    public static string Create(string systemInfo, string settingsPath, IEnumerable<string> driverFolders, string? desktop = null, string? steamLogs = null)
    {
        desktop ??= Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!Directory.Exists(desktop)) throw new IOException("The Desktop folder was not found.");
        var (user, profiles) = CurrentUser();
        string[] computers = ComputerNames(), steamAccounts = SteamAccountNames();
        string[] serials = [];
        try
        {
            if ((steamLogs ?? SteamLogFolder()) is string serialLogs)
                serials = [.. new[] { "vrserver.txt", "vrserver.previous.txt" }
                    .Select(name => Path.Combine(serialLogs, name))
                    .Where(File.Exists)
                    .SelectMany(path => FindSerials(ReadTail(path, SteamLogLimit)))
                    .Distinct(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        string Clean(string text) => Scrub(text, user, profiles, computers, steamAccounts, serials);
        string path = Path.Combine(desktop, DestinationFileName(DateTime.Now)), temporary = path + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                void Add(string name, Func<string> read)
                {
                    try { AddText(zip, name, Clean(read())); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        AddText(zip, name + ".error.txt", Clean($"Could not read this file: {ex.Message}"));
                    }
                }
                void AddIfExists(string name, string source, long limit)
                {
                    if (File.Exists(source)) Add(name, () => ReadTail(source, limit));
                }
                AddText(zip, "system-info.txt", Clean(systemInfo));
                // The log rotates at 5 MB; the cap only matters for a file that grew some other way.
                AddIfExists("debug.log", DebugLog.FilePath, 2 * DebugLog.DefaultMaxBytes);
                AddIfExists("debug.old.log", DebugLog.OldFilePath, 2 * DebugLog.DefaultMaxBytes);
                AddIfExists("settings.json", settingsPath, SteamLogLimit);
                foreach (string folder in TraceFolders(driverFolders).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string trace = Path.Combine(folder, "3d-drag-trace.csv");
                    if (!File.Exists(trace)) continue;
                    AddIfExists("3d-drag-trace.csv", trace, SteamLogLimit);
                    break;
                }
                if ((steamLogs ?? SteamLogFolder()) is string logs)
                {
                    foreach (string name in new[] { "vrserver.txt", "vrcompositor.txt", "vrmonitor.txt" })
                        AddIfExists("steamvr/" + name, Path.Combine(logs, name), SteamLogLimit);
                    FileInfo[] clients = [];
                    try
                    {
                        clients = [.. new DirectoryInfo(logs).GetFiles("vrclient_*.txt").Where(file => file.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                            .OrderByDescending(file => file.LastWriteTimeUtc).Take(RecentClientLogs)];
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AddText(zip, "steamvr/vrclient.error.txt", Clean($"Could not list the vrclient logs: {ex.Message}")); }
                    foreach (var client in clients) AddIfExists("steamvr/" + client.Name, client.FullName, SteamLogLimit);
                }
            }
            File.Move(temporary, path, overwrite: true);
            return path;
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void AddText(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(new UTF8Encoding(false).GetBytes(text));
    }

    /// <summary>Opens Explorer with the zip selected.</summary>
    public static void Reveal(string path)
    {
        // Full path: a bare "explorer.exe" would be looked up in the app's own folder first. The zip path is ours and cannot hold a quote.
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var info = new ProcessStartInfo(explorer) { UseShellExecute = false, Arguments = $"/select,\"{path}\"" };
        using var process = Process.Start(info);
    }
}
