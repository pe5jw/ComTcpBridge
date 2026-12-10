using System.Text.RegularExpressions;

namespace ComTcpBridge;

/// <summary>Dialog to add or edit one bridge (COM port + host + TCP port). Fixed layout (no AutoSize).</summary>
sealed class BridgeForm : Form
{
    readonly ComboBox cbCom = new() { DropDownStyle = ComboBoxStyle.DropDown, Location = new Point(196, 14), Size = new Size(190, 23) };
    readonly TextBox tbHost = new() { Location = new Point(196, 48), Size = new Size(190, 23) };
    readonly NumericUpDown nudPort = new() { Minimum = 1, Maximum = 65535, Value = 4532, Location = new Point(196, 82), Size = new Size(90, 23) };
    readonly Func<string, bool> conflict;

    public BridgeConfig Result { get; }

    public BridgeForm(BridgeConfig bridge, IReadOnlyList<string> freePorts, Func<string, bool> conflict, bool isNew)
    {
        Result = bridge;
        this.conflict = conflict;

        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(402, 170);
        Text = isNew ? "Add bridge" : "Edit bridge";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        var items = new List<string>();
        if (!string.IsNullOrEmpty(bridge.ComPort)) items.Add(bridge.ComPort);
        foreach (var p in freePorts) if (!items.Contains(p)) items.Add(p);
        cbCom.Items.AddRange(items.Cast<object>().ToArray());
        cbCom.Text = bridge.ComPort;
        tbHost.Text = bridge.Host;
        nudPort.Value = Math.Clamp(bridge.TcpPort, 1, 65535);

        var ok = new Button { Text = "OK", Location = new Point(184, 120), Size = new Size(100, 34) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(292, 120), Size = new Size(100, 34) };
        ok.Click += (_, _) => OnOk();
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(new Label { Text = "COM port:", Location = new Point(12, 18), AutoSize = true });
        Controls.Add(cbCom);
        Controls.Add(new Label { Text = "IP address / hostname:", Location = new Point(12, 52), AutoSize = true });
        Controls.Add(tbHost);
        Controls.Add(new Label { Text = "TCP port:", Location = new Point(12, 86), AutoSize = true });
        Controls.Add(nudPort);
        Controls.Add(ok);
        Controls.Add(cancel);
    }

    void OnOk()
    {
        try
        {
            var com = cbCom.Text.Trim().ToUpperInvariant();
            var host = tbHost.Text.Trim();

            if (!Regex.IsMatch(com, @"^COM\d{1,3}$"))
            {
                MessageBox.Show(this, "Enter a valid COM port, for example COM11.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (conflict(com))
            {
                MessageBox.Show(this, $"{com} is already in use or reserved. Choose another port.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (host.Length == 0 || host.Any(char.IsWhiteSpace))
            {
                MessageBox.Show(this, "Enter an IP address or hostname.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Result.ComPort = com;
            Result.Host = host;
            Result.TcpPort = (int)nudPort.Value;
            DialogResult = DialogResult.OK;
        }
        catch (Exception e)
        {
            Log.Write("BridgeForm OK: " + e);
            MessageBox.Show(this, e.Message, Text);
        }
    }
}
