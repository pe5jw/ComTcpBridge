namespace ComTcpBridge;

/// <summary>Manages all bridges: add, edit, delete, enable/disable. Fixed layout (no AutoSize).</summary>
sealed class ConfigForm : Form
{
    readonly ListView lv = new()
    {
        View = View.Details,
        FullRowSelect = true,
        CheckBoxes = true,
        HideSelection = false,
        MultiSelect = false,
        Location = new Point(12, 64),
        Size = new Size(464, 200),
    };
    readonly CheckBox cbAuto = new() { Text = "Start automatically at logon", AutoSize = true, Location = new Point(12, 280) };
    readonly Button btnAdd = new() { Text = "Add…", Location = new Point(488, 64), Size = new Size(116, 34) };
    readonly Button btnEdit = new() { Text = "Edit…", Location = new Point(488, 104), Size = new Size(116, 34) };
    readonly Button btnDel = new() { Text = "Delete", Location = new Point(488, 144), Size = new Size(116, 34) };

    readonly HashSet<int> systemUsed;
    readonly List<BridgeConfig> items;
    bool loading;

    public AppConfig Result { get; private set; }
    public bool AutoStartChosen => cbAuto.Checked;

    public ConfigForm(AppConfig current, HashSet<int> systemUsed, bool autoStart, bool first)
    {
        this.systemUsed = systemUsed;
        items = current.Bridges.Select(b => b.Clone()).ToList();
        Result = current.Clone();

        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(620, 378);
        Text = first ? "ComTcpBridge – first-time setup" : "ComTcpBridge – configuration";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        TopMost = true;   // only to come to the front when opening; see Shown

        cbAuto.Checked = autoStart;

        var hint = new Label
        {
            AutoSize = false,
            Location = new Point(12, 12),
            Size = new Size(596, 42),
            Text = "Each bridge is a virtual COM port that is connected through to a TCP address. " +
                   "Use the checkbox to enable or disable a bridge.",
        };

        lv.Columns.Add("COM port", 110);
        lv.Columns.Add("IP address / hostname", 220);
        lv.Columns.Add("TCP port", 100);
        lv.ItemChecked += (_, e) =>
        {
            if (!loading && e.Item?.Tag is BridgeConfig b) b.Enabled = e.Item.Checked;
        };
        lv.DoubleClick += (_, _) => Guard(EditSelected);
        lv.SelectedIndexChanged += (_, _) => UpdateButtons();

        btnAdd.Click += (_, _) => Guard(AddBridge);
        btnEdit.Click += (_, _) => Guard(EditSelected);
        btnDel.Click += (_, _) => Guard(DeleteSelected);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(380, 330), Size = new Size(110, 36) };
        var cancel = new Button { Text = first ? "Exit" : "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(498, 330), Size = new Size(110, 36) };
        ok.Click += (_, _) => { Result.Bridges = items; };
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(hint);
        Controls.Add(lv);
        Controls.Add(btnAdd);
        Controls.Add(btnEdit);
        Controls.Add(btnDel);
        Controls.Add(cbAuto);
        Controls.Add(ok);
        Controls.Add(cancel);

        Reload();

        Shown += (_, _) =>
        {
            Activate();
            TopMost = false;                         // do not stay on top permanently, otherwise sub-dialogs get confused
            if (items.Count == 0)
                BeginInvoke(new Action(() => Guard(AddBridge)));   // first run: immediately prompt for a bridge
        };
    }

    void Guard(Action a)
    {
        try { a(); }
        catch (Exception e)
        {
            Log.Write("Config window: " + e);
            MessageBox.Show(this, "Something went wrong:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void Reload()
    {
        loading = true;
        try
        {
            lv.Items.Clear();
            foreach (var b in items)
            {
                var li = new ListViewItem(new[] { b.ComPort, b.Host, b.TcpPort.ToString() }) { Tag = b };
                lv.Items.Add(li);
                li.Checked = b.Enabled;
            }
        }
        finally { loading = false; }
        UpdateButtons();
    }

    void UpdateButtons()
    {
        var has = lv.SelectedItems.Count > 0;
        btnEdit.Enabled = has;
        btnDel.Enabled = has;
    }

    /// <summary>All COM numbers that are taken, except (optionally) the bridge's own.</summary>
    HashSet<int> TakenExcept(BridgeConfig? self)
    {
        var taken = new HashSet<int>(systemUsed);
        foreach (var b in items)
            if (!ReferenceEquals(b, self) && Com0com.Num(b.ComPort) is int n) taken.Add(n);
        return taken;
    }

    void AddBridge()
    {
        var free = Com0com.FreeComNames(TakenExcept(null));
        var nb = new BridgeConfig { ComPort = free.FirstOrDefault() ?? "COM20" };

        using var f = new BridgeForm(nb, free, com => Conflict(com, null), isNew: true);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        items.Add(f.Result);
        Reload();
        if (lv.Items.Count > 0) lv.Items[lv.Items.Count - 1].Selected = true;
    }

    void EditSelected()
    {
        if (lv.SelectedItems.Count == 0) return;
        var idx = lv.SelectedItems[0].Index;
        var original = items[idx];
        var free = Com0com.FreeComNames(TakenExcept(original));

        using var f = new BridgeForm(original.Clone(), free, com => Conflict(com, original), isNew: false);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        items[idx] = f.Result;
        Reload();
        lv.Items[idx].Selected = true;
    }

    void DeleteSelected()
    {
        if (lv.SelectedItems.Count == 0) return;
        var idx = lv.SelectedItems[0].Index;
        if (MessageBox.Show(this, $"Delete bridge {items[idx].Label}?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        items.RemoveAt(idx);
        Reload();
    }

    bool Conflict(string com, BridgeConfig? self) =>
        Com0com.Num(com) is int n && TakenExcept(self).Contains(n);
}
