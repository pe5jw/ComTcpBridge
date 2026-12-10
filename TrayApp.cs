using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace ComTcpBridge;

sealed class TrayApp : ApplicationContext
{
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu;
    readonly List<ToolStripItem> statusItems = new();
    readonly Dictionary<BridgeState, Icon> icons = new();
    readonly System.Windows.Forms.Timer startTimer = new() { Interval = 150 };

    readonly Dictionary<Guid, Bridge> bridges = new();
    readonly Dictionary<Guid, (BridgeState State, string Text)> states = new();

    SynchronizationContext ui = null!;
    AppConfig cfg;
    string? dir;                    // com0com folder
    bool cleaned;
    bool busy;

    public TrayApp()
    {
        cfg = AppConfig.Load();

        foreach (var (s, c) in new[]
        {
            (BridgeState.Idle, Color.Gray),
            (BridgeState.Connecting, Color.Orange),
            (BridgeState.Connected, Color.LimeGreen),
            (BridgeState.Error, Color.Crimson),
        })
            icons[s] = MakeIcon(c);

        menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Configure…", null, (_, _) => Run(() => ConfigureAsync(false)));
        menu.Items.Add("Restart", null, (_, _) => Run(RestartAsync));
        menu.Items.Add("Open log", null, (_, _) => OpenLog());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        tray = new NotifyIcon
        {
            Icon = icons[BridgeState.Idle],
            Visible = true,
            ContextMenuStrip = menu,
            Text = "ComTcpBridge",
        };
        tray.DoubleClick += (_, _) => Run(() => ConfigureAsync(false));
        RefreshUi();

        SystemEvents.SessionEnding += (_, _) => Cleanup();
        Application.ApplicationExit += (_, _) => Cleanup();

        // Start only once the message loop is running (so await resumes on the UI thread).
        startTimer.Tick += (_, _) => { startTimer.Stop(); Run(StartupAsync); };
        startTimer.Start();
    }

    /// <summary>Runs an async action from an event handler and logs every error (otherwise it would vanish silently).</summary>
    async void Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e)
        {
            Log.Write("ERROR (async): " + e);
            try { MessageBox.Show("Something went wrong:\n" + e.Message, "ComTcpBridge", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            catch { }
        }
    }

    // ---------- startup ----------

    async Task StartupAsync()
    {
        ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        try
        {
            dir = Com0com.Detect(cfg.Com0comDir);
            if (dir == null)
            {
                using var mf = new Com0comMissingForm(cfg.Com0comDir);
                if (mf.ShowDialog() != DialogResult.OK || mf.FoundDir == null)
                {
                    ExitApp();
                    return;
                }
                dir = mf.FoundDir;
            }

            // remember the folder only when it is not one of the default locations
            if (Com0com.FindDir(null) == null && cfg.Com0comDir != dir)
            {
                cfg.Com0comDir = dir;
                cfg.Save();
            }
            if (!Com0com.DriverRegistered())
                Log.Write("Warning: the com0com driver service was not found; setupc may fail.");

            if (cfg.Bridges.Count == 0)
            {
                await ConfigureAsync(first: true);
                return;
            }
            await ApplyAndStartAsync(null);
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    // ---------- configuration ----------

    async Task ConfigureAsync(bool first)
    {
        if (busy || dir == null) return;
        busy = true;
        List<int> removed;
        try
        {
            Dictionary<int, Com0com.PairInfo> pairs;
            try { pairs = await Task.Run(() => Com0com.List(dir)); }
            catch (Exception e) { Fail(e); return; }

            var own = cfg.Bridges.Where(b => b.PairIndex != null).Select(b => (string?)b.ComPort);
            var used = Com0com.UsedComNumbers(pairs.Values, own);

            using var f = new ConfigForm(cfg, used, AutoStart.IsEnabled(), first);
            if (f.ShowDialog() != DialogResult.OK)
            {
                if (first) { busy = false; ExitApp(); }
                return;
            }

            var old = cfg;
            var neu = f.Result;
            removed = old.Bridges
                .Where(b => b.PairIndex != null && !neu.Bridges.Any(n => n.Id == b.Id))
                .Select(b => b.PairIndex!.Value)
                .ToList();

            cfg = neu;
            cfg.Save();

            try { AutoStart.Set(f.AutoStartChosen); }
            catch (Exception e)
            {
                Log.Write("Autostart: " + e.Message);
                MessageBox.Show("Setting up autostart failed:\n" + e.Message, "ComTcpBridge");
            }
        }
        finally { busy = false; }

        await ApplyAndStartAsync(removed);
    }

    // ---------- pairs + bridges ----------

    async Task ApplyAndStartAsync(List<int>? removedPairs)
    {
        if (dir == null) return;
        var d = dir;
        try
        {
            await StopBridgesAsync();
            states.Clear();
            foreach (var b in cfg.Bridges.Where(b => b.Enabled))
                states[b.Id] = (BridgeState.Connecting, "Preparing port…");
            RefreshUi();

            var c = cfg;
            var rem = removedPairs ?? new List<int>();
            var errors = await Task.Run(() => Reconcile(d, c, rem));

            foreach (var b in cfg.Bridges.Where(b => b.Enabled))
            {
                if (errors.TryGetValue(b.Id, out var err))
                {
                    states[b.Id] = (BridgeState.Error, err);
                    continue;
                }

                var id = b.Id;
                var br = new Bridge($@"\\.\CNCB{b.PairIndex}", b.Host, b.TcpPort);
                br.StateChanged += (s, t) => ui.Post(_ =>
                {
                    if (bridges.TryGetValue(id, out var cur) && ReferenceEquals(cur, br))
                    {
                        states[id] = (s, t);
                        RefreshUi();
                    }
                }, null);
                bridges[id] = br;
                br.Start();
            }
            RefreshUi();

            if (errors.Count > 0)
            {
                var lines = cfg.Bridges.Where(b => errors.ContainsKey(b.Id)).Select(b => $"{b.Label}: {errors[b.Id]}");
                MessageBox.Show("Not all bridges could be started:\n\n" + string.Join("\n", lines),
                    "ComTcpBridge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    /// <summary>Makes sure every enabled bridge has a com0com pair and removes pairs of deleted/disabled bridges.</summary>
    static Dictionary<Guid, string> Reconcile(string dir, AppConfig c, List<int> removed)
    {
        var errors = new Dictionary<Guid, string>();

        var pairs = Com0com.List(dir);
        foreach (var idx in removed)
        {
            if (!pairs.ContainsKey(idx)) continue;
            try { Com0com.Remove(dir, idx); }
            catch (Exception e) { Log.Write($"Removing pair {idx} failed: {e.Message}"); }
        }

        foreach (var b in c.Bridges.Where(b => !b.Enabled && b.PairIndex != null))
        {
            try
            {
                if (pairs.ContainsKey(b.PairIndex!.Value)) Com0com.Remove(dir, b.PairIndex.Value);
                b.PairIndex = null;
            }
            catch (Exception e) { Log.Write($"Removing pair {b.PairIndex} failed: {e.Message}"); }
        }
        c.Save();

        foreach (var b in c.Bridges.Where(b => b.Enabled))
        {
            try
            {
                b.PairIndex = EnsurePair(dir, b);
                c.Save();
            }
            catch (Exception e)
            {
                Log.Write($"Bridge {b.Label}: {e}");
                errors[b.Id] = e.Message.Split('\n')[0];
            }
        }
        return errors;
    }

    static int EnsurePair(string dir, BridgeConfig b)
    {
        var pairs = Com0com.List(dir);

        if (b.PairIndex is int p && pairs.TryGetValue(p, out var mine))
        {
            if (!string.Equals(mine.AName, b.ComPort, StringComparison.OrdinalIgnoreCase))
            {
                CheckFree(pairs, b.ComPort, mine.AName);
                Com0com.Rename(dir, p, b.ComPort);
            }
            return p;
        }

        CheckFree(pairs, b.ComPort, null);
        var before = pairs.Keys.ToHashSet();
        Com0com.Install(dir, b.ComPort);
        var after = Com0com.List(dir);
        var created = after.Keys.Except(before).ToList();
        if (created.Count != 1)
            throw new InvalidOperationException("Could not find the newly created port pair after installation.");
        return created[0];
    }

    static void CheckFree(Dictionary<int, Com0com.PairInfo> pairs, string com, string? ownCurrentName)
    {
        var used = Com0com.UsedComNumbers(pairs.Values, new[] { ownCurrentName });
        if (Com0com.Num(com) is int n && used.Contains(n))
            throw new InvalidOperationException($"{com} is already in use or reserved. Choose another port via Configure.");
    }

    // ---------- menu actions ----------

    async Task RestartAsync()
    {
        if (busy || dir == null) return;
        await ApplyAndStartAsync(null);
    }

    static void OpenLog()
    {
        try
        {
            if (!File.Exists(Log.FilePath)) Log.Write("Log created");
            Process.Start(new ProcessStartInfo(Log.FilePath) { UseShellExecute = true });
        }
        catch { }
    }

    void ExitApp()
    {
        tray.Text = "Cleaning up…";
        Cleanup();
        tray.Visible = false;
        tray.Dispose();
        ExitThread();
    }

    // ---------- cleanup ----------

    async Task StopBridgesAsync()
    {
        var all = bridges.Values.ToList();
        bridges.Clear();
        if (all.Count == 0) return;
        Log.Write($"Stopping {all.Count} bridge(s)…");
        await Task.Run(() =>
        {
            foreach (var b in all)
            {
                try { b.Dispose(); } catch (Exception e) { Log.Write("Stopping failed: " + e.Message); }
            }
        });
        Log.Write("Bridges stopped");
    }

    void StopBridges()
    {
        var all = bridges.Values.ToList();
        bridges.Clear();
        foreach (var b in all)
        {
            try { b.Dispose(); } catch { }
        }
    }

    void Cleanup()
    {
        if (cleaned) return;
        cleaned = true;
        StopBridges();
        try
        {
            if (dir != null && cfg.Bridges.Any(b => b.PairIndex != null))
            {
                var pairs = Com0com.List(dir);
                foreach (var b in cfg.Bridges.Where(b => b.PairIndex != null))
                {
                    try
                    {
                        if (pairs.ContainsKey(b.PairIndex!.Value)) Com0com.Remove(dir, b.PairIndex.Value);
                        b.PairIndex = null;
                    }
                    catch (Exception e) { Log.Write($"Cleaning up {b.Label} failed: {e.Message}"); }
                }
                cfg.Save();
            }
        }
        catch (Exception e) { Log.Write("Cleanup failed: " + e.Message); }
    }

    // ---------- status ----------

    void Fail(Exception e)
    {
        Log.Write("ERROR: " + e);
        foreach (var b in cfg.Bridges.Where(b => b.Enabled))
            states[b.Id] = (BridgeState.Error, e.Message.Split('\n')[0]);
        RefreshUi();
        MessageBox.Show(e.Message, "ComTcpBridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    void RefreshUi()
    {
        // rebuild the status lines at the top of the menu
        foreach (var i in statusItems) menu.Items.Remove(i);
        statusItems.Clear();

        var active = cfg.Bridges.Where(b => b.Enabled).ToList();
        int pos = 0;
        void AddStatus(string text)
        {
            var it = new ToolStripMenuItem(text) { Enabled = false };
            menu.Items.Insert(pos++, it);
            statusItems.Add(it);
        }

        if (active.Count == 0) AddStatus("No bridges enabled");

        var tip = new List<string>();
        var all = new List<BridgeState>();
        foreach (var b in active)
        {
            var (s, t) = states.TryGetValue(b.Id, out var v) ? v : (BridgeState.Idle, "Stopped");
            all.Add(s);
            AddStatus($"{b.Label} – {t}");
            tip.Add($"{b.ComPort}⇄{b.Host}:{b.TcpPort} " + s switch
            {
                BridgeState.Connected => "connected",
                BridgeState.Connecting => "connecting",
                BridgeState.Error => "error",
                _ => "off",
            });
        }

        var overall =
            all.Count == 0 ? BridgeState.Idle :
            all.Contains(BridgeState.Error) ? BridgeState.Error :
            all.Contains(BridgeState.Connecting) ? BridgeState.Connecting :
            all.All(x => x == BridgeState.Connected) ? BridgeState.Connected :
            BridgeState.Idle;
        tray.Icon = icons[overall];

        var text = tip.Count == 0 ? "ComTcpBridge" : string.Join("\n", tip);
        tray.Text = text.Length <= 127 ? text : text[..124] + "…";
    }

    static Icon MakeIcon(Color c)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fill = new SolidBrush(c);
            using var pen = new Pen(Color.FromArgb(70, 0, 0, 0), 2f);
            g.FillEllipse(fill, 3, 3, 26, 26);
            g.DrawEllipse(pen, 3, 3, 26, 26);
            using var w = new Pen(Color.White, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            // two arrows (⇄)
            g.DrawLine(w, 9, 12, 23, 12); g.DrawLine(w, 23, 12, 19, 8); g.DrawLine(w, 23, 12, 19, 16);
            g.DrawLine(w, 23, 21, 9, 21); g.DrawLine(w, 9, 21, 13, 17); g.DrawLine(w, 9, 21, 13, 25);
        }
        var h = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(h).Clone(); }
        finally { Native.DestroyIcon(h); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tray.Dispose();
            startTimer.Dispose();
            foreach (var i in icons.Values) i.Dispose();
        }
        base.Dispose(disposing);
    }
}
