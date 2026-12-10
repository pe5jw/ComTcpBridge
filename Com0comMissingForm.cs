using System.Diagnostics;

namespace ComTcpBridge;

/// <summary>
/// Shown when com0com cannot be found. Lets the user open the download page, run a downloaded
/// installer, or point to an existing installation. Fixed layout (no AutoSize).
/// </summary>
sealed class Com0comMissingForm : Form
{
    // Project page of com0com (not hosted or redistributed by this project).
    const string DownloadUrl = "https://sourceforge.net/projects/com0com/";

    readonly Label status = new() { AutoSize = false, Location = new Point(12, 128), Size = new Size(596, 40) };
    readonly string? hint;
    readonly Button btnOpen = new() { Text = "Open download page", Location = new Point(12, 180), Size = new Size(190, 36) };
    readonly Button btnInstall = new() { Text = "Run installer…", Location = new Point(210, 180), Size = new Size(190, 36) };
    readonly Button btnFolder = new() { Text = "Select folder…", Location = new Point(408, 180), Size = new Size(200, 36) };
    readonly Button btnCheck = new() { Text = "Check again", Location = new Point(12, 232), Size = new Size(190, 36) };
    readonly Button btnExit = new() { Text = "Exit", DialogResult = DialogResult.Cancel, Location = new Point(408, 232), Size = new Size(200, 36) };

    public string? FoundDir { get; private set; }

    public Com0comMissingForm(string? hint)
    {
        this.hint = hint;

        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(620, 284);
        Text = "ComTcpBridge – com0com not found";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        TopMost = true;
        CancelButton = btnExit;

        var msg = new Label
        {
            AutoSize = false,
            Location = new Point(12, 12),
            Size = new Size(596, 108),
            Text = "ComTcpBridge needs com0com to create the virtual COM ports, but it was not found on this computer.\n\n" +
                   "com0com is a Windows driver and has to be installed once (administrator rights required); " +
                   "it cannot be used without installing. Download it from the project page, run its installer, " +
                   "and then press \"Check again\" (or choose the downloaded installer / an existing installation below).",
        };
        status.Text = "Status: com0com not found.";

        btnOpen.Click += (_, _) => Guard(OpenDownloadPage);
        btnInstall.Click += async (_, _) => await GuardAsync(RunInstallerAsync);
        btnFolder.Click += (_, _) => Guard(SelectFolder);
        btnCheck.Click += (_, _) => Guard(Recheck);

        Controls.Add(msg);
        Controls.Add(status);
        Controls.Add(btnOpen);
        Controls.Add(btnInstall);
        Controls.Add(btnFolder);
        Controls.Add(btnCheck);
        Controls.Add(btnExit);

        Shown += (_, _) => { Activate(); TopMost = false; };
    }

    void Guard(Action a)
    {
        try { a(); }
        catch (Exception e)
        {
            Log.Write("com0com dialog: " + e);
            MessageBox.Show(this, "Something went wrong:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    async Task GuardAsync(Func<Task> a)
    {
        try { await a(); }
        catch (Exception e)
        {
            Log.Write("com0com dialog: " + e);
            MessageBox.Show(this, "Something went wrong:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void OpenDownloadPage() =>
        Process.Start(new ProcessStartInfo(DownloadUrl) { UseShellExecute = true });

    async Task RunInstallerAsync()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Select the com0com installer",
            Filter = "Installers (*.exe;*.msi)|*.exe;*.msi|All files (*.*)|*.*",
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;

        var answer = MessageBox.Show(this,
            $"Run this installer?\n\n{ofd.FileName}\n\nOnly run installers that you obtained from a source you trust.",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer != DialogResult.Yes) return;

        status.Text = "Status: installer running – finish it, then this window checks again…";
        btnInstall.Enabled = false;
        try
        {
            var psi = new ProcessStartInfo(ofd.FileName)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(ofd.FileName) ?? "",
            };
            using var p = Process.Start(psi);
            if (p != null) await Task.Run(() => p.WaitForExit());
        }
        finally { btnInstall.Enabled = true; }

        Recheck();
    }

    void SelectFolder()
    {
        using var fb = new FolderBrowserDialog { Description = "Select the com0com folder (contains setupc.exe)" };
        if (!string.IsNullOrEmpty(hint) && Directory.Exists(hint)) fb.SelectedPath = hint;
        if (fb.ShowDialog(this) != DialogResult.OK) return;

        if (Com0com.FindDir(fb.SelectedPath) is string d) Accept(d);
        else status.Text = "Status: setupc.exe was not found in that folder.";
    }

    void Recheck()
    {
        if (Com0com.Detect(hint) is string d) Accept(d);
        else status.Text = "Status: com0com still not found. If the installer finished, restart this check in a moment.";
    }

    void Accept(string dir)
    {
        FoundDir = dir;
        DialogResult = DialogResult.OK;
    }
}
