using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ComTcpBridge;

/// <summary>Thin wrapper around com0com's setupc.exe plus helpers for finding free COM numbers.</summary>
static class Com0com
{
    public sealed record PairInfo(int Index, string AName, string BName);

    static readonly Regex LineRx = new(@"^\s*CNC([AB])(\d+)\s+(.*?)\s*$", RegexOptions.Compiled);
    static readonly Regex PortNameRx = new(@"PortName=([^,\s]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string? FindDir(string? hint)
    {
        var candidates = new List<string?> { hint };
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "com0com"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "com0com"));
        foreach (var c in candidates)
            if (!string.IsNullOrWhiteSpace(c) && File.Exists(Path.Combine(c, "setupc.exe")))
                return c;
        return null;
    }

    /// <summary>
    /// Looks for a com0com installation: configured/default folders first, then the list of
    /// installed programs. Returns the folder that contains setupc.exe, or null.
    /// </summary>
    public static string? Detect(string? hint)
    {
        var d = FindDir(hint);
        if (d != null) return d;

        try
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var uninstall = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall == null) continue;

                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var k = uninstall.OpenSubKey(name);
                    var display = k?.GetValue("DisplayName") as string;
                    if (display == null || !display.Contains("com0com", StringComparison.OrdinalIgnoreCase)) continue;

                    var candidates = new List<string?> { k!.GetValue("InstallLocation") as string };
                    var un = (k.GetValue("UninstallString") as string)?.Trim().Trim('"');
                    if (!string.IsNullOrEmpty(un))
                    {
                        // UninstallString may be quoted and followed by arguments
                        var exeEnd = un.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                        var exe = exeEnd >= 0 ? un[..(exeEnd + 4)].Trim('"') : un;
                        candidates.Add(Path.GetDirectoryName(exe));
                    }
                    foreach (var c in candidates)
                        if (!string.IsNullOrWhiteSpace(c) && File.Exists(Path.Combine(c, "setupc.exe")))
                            return c;
                }
            }
        }
        catch (Exception e) { Log.Write("com0com detection (registry): " + e.Message); }

        return null;
    }

    /// <summary>True if the com0com kernel driver service is registered with Windows (advisory check).</summary>
    public static bool DriverRegistered()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\com0com");
            return k != null;
        }
        catch { return false; }
    }

    public static (int Code, string Output) Run(string dir, string args, int timeoutMs = 90_000)
    {
        var psi = new ProcessStartInfo(Path.Combine(dir, "setupc.exe"), args)
        {
            WorkingDirectory = dir,          // setupc looks for its .inf files in the current directory
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.Default,
            StandardErrorEncoding = Encoding.Default,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("setupc could not be started");
        var sb = new StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { }
            throw new TimeoutException("setupc is not responding (timeout)");
        }
        p.WaitForExit(); // make sure async output has been fully read
        string output;
        lock (sb) output = sb.ToString().Trim();
        Log.Write($"setupc {args} -> {p.ExitCode}  {output.Replace(Environment.NewLine, " | ")}");
        return (p.ExitCode, output);
    }

    public static Dictionary<int, PairInfo> List(string dir)
    {
        var (code, output) = Run(dir, "list", 30_000);
        if (code != 0) throw new InvalidOperationException($"setupc list failed ({code}): {output}\n\nIs the com0com driver installed? See the Troubleshooting section of the README.");

        var a = new Dictionary<int, string>();
        var b = new Dictionary<int, string>();
        foreach (var line in output.Split('\n'))
        {
            var m = LineRx.Match(line.TrimEnd('\r'));
            if (!m.Success) continue;
            var side = m.Groups[1].Value;
            var idx = int.Parse(m.Groups[2].Value);
            var prms = m.Groups[3].Value;
            var pn = PortNameRx.Match(prms);
            var name = pn.Success && pn.Groups[1].Value != "-" ? pn.Groups[1].Value : $"CNC{side}{idx}";
            (side == "A" ? a : b)[idx] = name;
        }

        var res = new Dictionary<int, PairInfo>();
        foreach (var idx in a.Keys.Union(b.Keys))
            res[idx] = new PairInfo(idx, a.GetValueOrDefault(idx, $"CNCA{idx}"), b.GetValueOrDefault(idx, $"CNCB{idx}"));
        return res;
    }

    /// <summary>Creates a new pair: side A gets <paramref name="comName"/>, side B stays CNCBn (internal).</summary>
    public static void Install(string dir, string comName)
    {
        var (code, output) = Run(dir, $"install PortName={comName} -");
        if (code != 0)
        {
            // fallback: explicit default name for side B
            (code, output) = Run(dir, $"install PortName={comName} PortName=-");
            if (code != 0) throw new InvalidOperationException(
                $"setupc install failed ({code}):\n{output}\n\n" +
                "If Windows reports a driver signature problem (e.g. error 52), see the Troubleshooting section of the README.");
        }
    }

    public static void Rename(string dir, int pair, string comName)
    {
        var (code, output) = Run(dir, $"change CNCA{pair} PortName={comName}");
        if (code != 0) throw new InvalidOperationException($"setupc change failed ({code}):\n{output}");
    }

    public static void Remove(string dir, int pair)
    {
        var (code, output) = Run(dir, $"remove {pair}", 60_000);
        if (code != 0) throw new InvalidOperationException($"setupc remove failed ({code}):\n{output}");
    }

    // ---------- free COM numbers ----------

    public static int? Num(string? s)
    {
        if (s == null) return null;
        var m = Regex.Match(s, @"^COM(\d+)$", RegexOptions.IgnoreCase);
        return m.Success ? int.Parse(m.Groups[1].Value) : null;
    }

    /// <summary>All COM numbers that are currently in use or reserved.</summary>
    public static HashSet<int> UsedComNumbers(IEnumerable<PairInfo> pairs, IEnumerable<string?>? ignoreNames = null)
    {
        var used = new HashSet<int>();

        try // active ports
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
            if (k != null)
                foreach (var v in k.GetValueNames())
                    if (Num(k.GetValue(v) as string) is int n) used.Add(n);
        }
        catch { }

        try // numbers reserved for (temporarily) absent devices
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\COM Name Arbiter");
            if (k?.GetValue("ComDB") is byte[] db)
                for (int i = 0; i < db.Length * 8; i++)
                    if ((db[i / 8] & (1 << (i % 8))) != 0) used.Add(i + 1);
        }
        catch { }

        foreach (var p in pairs)
        {
            if (Num(p.AName) is int a) used.Add(a);
            if (Num(p.BName) is int b) used.Add(b);
        }

        if (ignoreNames != null)
            foreach (var nm in ignoreNames)
                if (Num(nm) is int own) used.Remove(own);
        return used;
    }

    public static List<string> FreeComNames(HashSet<int> used, int max = 30)
    {
        var list = new List<string>();
        for (int n = 3; n <= 255 && list.Count < max; n++)
            if (!used.Contains(n)) list.Add("COM" + n);
        return list;
    }
}
