namespace VpnOnFocus;

internal sealed class SettingsForm : Form
{
    private readonly ComboBox _client = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _profiles = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _startWithWindows = new()
    {
        Text = "Запускать при входе в Windows",
        AutoSize = true,
        Anchor = AnchorStyles.Left
    };
    private readonly TabControl _appTabs = new() { Dock = DockStyle.Fill };
    private readonly CheckedListBox _connectApps = AppList("Приложения для включения VPN");
    private readonly CheckedListBox _disconnectApps = AppList("Приложения для отключения VPN");
    private readonly Label _status = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true,
        AccessibleName = "Состояние мониторинга"
    };
    private readonly ToolTip _hints = new();
    private readonly List<AppRule> _addedApps;
    private readonly TableLayoutPanel _profileRow;
    private readonly Action<Settings> _save;
    private readonly VpnProfile? _initialProfile;

    public SettingsForm(Settings settings, Action<Settings> save)
    {
        _save = save;
        _initialProfile = settings.WindowsProfile;
        _addedApps = new List<AppRule>(settings.Applications.Concat(settings.DisconnectApplications));
        _startWithWindows.Checked = settings.StartWithWindows;

        Text = "VPN при открытии приложений";
        Icon = SystemIcons.Application;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(620, 480);
        MinimumSize = new Size(510, 420);
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;

        var refresh = new Button { Text = "Обновить список", AutoSize = true };
        refresh.Click += (_, _) =>
        {
            RefreshApplications();
            if (IsWindowsVpn)
                LoadProfiles();
        };
        var browse = new Button { Text = "Добавить .exe…", AutoSize = true };
        browse.Click += (_, _) => BrowseExecutable();
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        actions.Controls.AddRange([refresh, browse]);

        var saveButton = new Button
        {
            Text = "Сохранить",
            AutoSize = true,
            MinimumSize = new Size(116, 34),
            Anchor = AnchorStyles.Right,
            BackColor = SystemColors.Highlight,
            ForeColor = SystemColors.HighlightText,
            FlatStyle = FlatStyle.Flat
        };
        saveButton.Click += (_, _) => Save();
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(_status, 0, 0);
        footer.Controls.Add(saveButton, 1, 0);

        _client.AccessibleName = "VPN-клиент";
        _client.Items.AddRange(["Happ", "VPN Windows"]);
        _profiles.AccessibleName = "Профиль VPN Windows";
        _profileRow = Field("Профиль Windows", _profiles);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 8,
            Padding = new Padding(18)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < layout.RowCount; row++)
            layout.RowStyles.Add(row == 4 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

        var heading = Caption("VPN по активному окну");
        heading.Font = new Font(Font.FontFamily, 18, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 14);
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(Field("VPN-клиент", _client), 0, 1);
        layout.Controls.Add(_profileRow, 0, 2);
        AddAppTab("Подключать VPN", _connectApps, _disconnectApps);
        AddAppTab("Отключать VPN", _disconnectApps, _connectApps);
        layout.Controls.Add(Caption("Приложения"), 0, 3);
        layout.Controls.Add(_appTabs, 0, 4);
        layout.Controls.Add(actions, 0, 5);
        layout.Controls.Add(_startWithWindows, 0, 6);
        layout.Controls.Add(footer, 0, 7);
        Controls.Add(layout);

        _client.SelectedIndexChanged += (_, _) =>
        {
            _profileRow.Visible = IsWindowsVpn;
            if (IsWindowsVpn)
                LoadProfiles();
        };
        _client.SelectedIndex = settings.Vpn == VpnKind.Windows ? 1 : 0;
        RefreshApplications(settings.Applications, settings.DisconnectApplications);
    }

    private bool IsWindowsVpn => _client.SelectedIndex == 1;

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

    private static CheckedListBox AppList(string accessibleName) => new()
    {
        Dock = DockStyle.Fill,
        CheckOnClick = true,
        IntegralHeight = false,
        DisplayMember = nameof(AppRule.Name),
        AccessibleName = accessibleName
    };

    private void AddAppTab(string title, CheckedListBox apps, CheckedListBox otherApps)
    {
        var tab = new TabPage(title);
        tab.Controls.Add(apps);
        _appTabs.TabPages.Add(tab);
        apps.SelectedIndexChanged += (_, _) => _hints.SetToolTip(apps, (apps.SelectedItem as AppRule)?.Value);
        apps.ItemCheck += (_, e) =>
        {
            if (e.NewValue != CheckState.Checked)
                return;

            var otherIndex = otherApps.Items.IndexOf(apps.Items[e.Index]);
            if (otherIndex >= 0)
                otherApps.SetItemChecked(otherIndex, false);
        };
    }

    private static TableLayoutPanel Field(string title, Control field)
    {
        var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.Controls.Add(Caption(title), 0, 0);
        row.Controls.Add(field, 1, 0);
        return row;
    }

    private void LoadProfiles()
    {
        var preferred = _profiles.SelectedItem as VpnProfile ?? _initialProfile;
        _profiles.Items.Clear();
        try
        {
            foreach (var profile in VpnClient.ReadWindowsProfiles())
                _profiles.Items.Add(profile);

            if (_profiles.Items.Count > 0)
                _profiles.SelectedIndex = preferred is null ? 0 : Math.Max(0, _profiles.Items.IndexOf(preferred));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetStatus(new MonitorStatus($"Не удалось прочитать профили VPN Windows. {error.Message}", true));
        }
    }

    private static AppRule[] CheckedApps(CheckedListBox apps) => apps.CheckedItems.Cast<AppRule>().ToArray();

    private void RefreshApplications() => RefreshApplications(CheckedApps(_connectApps), CheckedApps(_disconnectApps));

    private void RefreshApplications(AppRule[] connect, AppRule[] disconnect)
    {
        var options = new List<AppRule>();
        foreach (var rule in Settings.DefaultApplications.Concat(_addedApps).Concat(connect).Concat(disconnect))
        {
            if (!options.Any(rule.SameIdentity))
                options.Add(rule);
        }

        foreach (var window in WindowCatalog.OpenWindows())
        {
            var processId = WindowCatalog.ProcessId(window);
            if (!WindowCatalog.IsAppWindow(window, processId) || WindowCatalog.Identify(window, processId) is not { } app)
                continue;

            if (!options.Any(rule => rule.Matches(app)))
                options.Add(app.ToRule());
        }

        var sorted = options.OrderBy(rule => rule.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        FillAppList(_connectApps, sorted, connect);
        FillAppList(_disconnectApps, sorted, disconnect);
    }

    private static void FillAppList(CheckedListBox apps, AppRule[] options, AppRule[] selected)
    {
        apps.BeginUpdate();
        try
        {
            apps.Items.Clear();
            foreach (var option in options)
                apps.Items.Add(option, selected.Any(option.SameIdentity));
        }
        finally
        {
            apps.EndUpdate();
        }
    }

    private void BrowseExecutable()
    {
        using var picker = new OpenFileDialog
        {
            Title = "Выберите исполняемый файл приложения",
            Filter = "Приложения Windows (*.exe)|*.exe",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;

        var app = new WindowApp(picker.FileName, null);
        var rule = _connectApps.Items.Cast<AppRule>().FirstOrDefault(option => option.Matches(app)) ?? app.ToRule();
        if (!_addedApps.Any(rule.SameIdentity))
            _addedApps.Add(rule);
        RefreshApplications();
        var selectedList = _appTabs.SelectedIndex == 1 ? _disconnectApps : _connectApps;
        selectedList.SetItemChecked(selectedList.Items.IndexOf(rule), true);
    }

    private void Save()
    {
        var profile = _profiles.SelectedItem as VpnProfile;
        if (IsWindowsVpn && profile is null)
        {
            SetStatus(new MonitorStatus("Создайте и выберите профиль VPN в параметрах Windows.", true));
            return;
        }

        _save(new Settings(IsWindowsVpn ? VpnKind.Windows : VpnKind.Happ, IsWindowsVpn ? profile : null,
            CheckedApps(_connectApps))
        {
            StartWithWindows = _startWithWindows.Checked,
            DisconnectApplications = CheckedApps(_disconnectApps)
        });
    }

    public void SetStatus(MonitorStatus status)
    {
        _status.Text = status.Message;
        _status.ForeColor = status.IsError ? Color.Firebrick : SystemColors.ControlText;
        _hints.SetToolTip(_status, status.Message);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _hints.Dispose();

        base.Dispose(disposing);
    }
}
