namespace VpnOnFocus;

internal sealed partial class SettingsForm : Form
{
    private const int ConnectColumn = 1;
    private const int DisconnectColumn = 2;

    private readonly DataGridView _apps = new();
    private readonly ComboBox _client = new();
    private readonly ComboBox _profiles = new();
    private readonly Label _profileLabel = new();
    private readonly CheckBox _startWithWindows = new();
    private readonly RadioButton _appsTab = new();
    private readonly RadioButton _sitesTab = new();
    private readonly FlowLayoutPanel _appTools = new();
    private readonly Panel _appPage = new();
    private readonly Panel _sitePage = new();
    private readonly TextBox _connectDomains = new();
    private readonly TextBox _disconnectDomains = new();
    private readonly Label _statusMarker = new();
    private readonly Label _status = new();
    private readonly ToolTip _hints = new();
    private readonly List<AppRule> _addedApps;
    private readonly Action<Settings> _save;
    private readonly VpnProfile? _initialProfile;

    public SettingsForm(Settings settings, Action<Settings> save)
    {
        _save = save;
        _initialProfile = settings.WindowsProfile;
        _addedApps = new List<AppRule>(settings.Applications.Concat(settings.DisconnectApplications));

        BuildLayout();
        _apps.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_apps.IsCurrentCellDirty && _apps.CurrentCell is DataGridViewCheckBoxCell)
                _apps.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _apps.CellValueChanged += AppActionChanged;
        _client.SelectedIndexChanged += (_, _) =>
        {
            _profileLabel.Visible = _profiles.Visible = IsWindowsVpn;
            if (IsWindowsVpn)
                LoadProfiles();
        };

        _client.SelectedIndex = settings.Vpn == VpnKind.Windows ? 1 : 0;
        _startWithWindows.Checked = settings.StartWithWindows;
        _connectDomains.Lines = settings.ConnectDomains;
        _disconnectDomains.Lines = settings.DisconnectDomains;
        RefreshApplications(settings.Applications, settings.DisconnectApplications);
    }

    private bool IsWindowsVpn => _client.SelectedIndex == 1;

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

    private void AppActionChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex is not (ConnectColumn or DisconnectColumn))
            return;

        var row = _apps.Rows[e.RowIndex];
        if (row.Cells[e.ColumnIndex].Value is true)
            row.Cells[e.ColumnIndex == ConnectColumn ? DisconnectColumn : ConnectColumn].Value = false;
    }

    private AppRule[] SelectedApps(int column) => _apps.Rows.Cast<DataGridViewRow>()
        .Where(row => row.Cells[column].Value is true)
        .Select(row => (AppRule)row.Tag!)
        .ToArray();

    private void RefreshApplications()
    {
        RefreshApplications(SelectedApps(ConnectColumn), SelectedApps(DisconnectColumn));
        if (IsWindowsVpn)
            LoadProfiles();
    }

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

        var previousRule = _apps.CurrentRow?.Tag as AppRule;
        var previousColumn = _apps.CurrentCell?.ColumnIndex ?? 0;
        _apps.SuspendLayout();
        try
        {
            _apps.Rows.Clear();
            foreach (var rule in options.OrderBy(rule => rule.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var shouldDisconnect = disconnect.Any(rule.SameIdentity);
                var row = _apps.Rows[_apps.Rows.Add(rule.Name, !shouldDisconnect && connect.Any(rule.SameIdentity), shouldDisconnect)];
                row.Tag = rule;
                row.Cells[0].ToolTipText = rule.Value;
                if (previousRule?.SameIdentity(rule) == true)
                    _apps.CurrentCell = row.Cells[previousColumn];
            }
        }
        finally
        {
            _apps.ResumeLayout();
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
        var rule = _apps.Rows.Cast<DataGridViewRow>().Select(row => (AppRule)row.Tag!)
            .FirstOrDefault(option => option.Matches(app)) ?? app.ToRule();
        if (!_addedApps.Any(rule.SameIdentity))
            _addedApps.Add(rule);

        var connect = SelectedApps(ConnectColumn);
        var disconnect = SelectedApps(DisconnectColumn);
        var isDisconnectRule = disconnect.Any(rule.SameIdentity);
        if (!isDisconnectRule && !connect.Any(rule.SameIdentity))
            connect = [.. connect, rule];

        RefreshApplications(connect, disconnect);
        var added = _apps.Rows.Cast<DataGridViewRow>().First(row => rule.SameIdentity((AppRule)row.Tag!));
        _apps.CurrentCell = added.Cells[isDisconnectRule ? DisconnectColumn : ConnectColumn];
        _apps.Focus();
    }

    private void Save()
    {
        var profile = _profiles.SelectedItem as VpnProfile;
        if (IsWindowsVpn && profile is null)
        {
            SetStatus(new MonitorStatus("Создайте и выберите профиль VPN в параметрах Windows.", true));
            return;
        }

        if (!TryReadSites(_connectDomains, out var connectDomains) || !TryReadSites(_disconnectDomains, out var disconnectDomains))
            return;

        if (connectDomains.Intersect(disconnectDomains, StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } duplicate)
        {
            _sitesTab.Checked = true;
            SetStatus(new MonitorStatus($"Домен {duplicate} указан в обоих списках. Оставьте одно действие.", true));
            return;
        }

        _save(new Settings(IsWindowsVpn ? VpnKind.Windows : VpnKind.Happ, IsWindowsVpn ? profile : null,
            SelectedApps(ConnectColumn))
        {
            StartWithWindows = _startWithWindows.Checked,
            DisconnectApplications = SelectedApps(DisconnectColumn),
            ConnectDomains = connectDomains,
            DisconnectDomains = disconnectDomains
        });
    }

    private bool TryReadSites(TextBox input, out string[] domains)
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var address in input.Lines)
        {
            if (string.IsNullOrWhiteSpace(address))
                continue;

            if (SiteRules.ReadDomain(address) is not { } domain)
            {
                _sitesTab.Checked = true;
                input.Focus();
                SetStatus(new MonitorStatus($"Не удалось распознать адрес сайта «{address.Trim()}».", true));
                domains = [];
                return false;
            }

            selected.Add(domain);
        }

        domains = selected.ToArray();
        return true;
    }

    public void SetStatus(MonitorStatus status)
    {
        _status.Text = status.Message;
        _status.AccessibleName = $"Состояние мониторинга. {status.Message}";
        _status.ForeColor = status.IsError ? ErrorText : SecondaryText;
        _statusMarker.ForeColor = status.IsError ? ErrorText : Accent;
        _hints.SetToolTip(_status, status.Message);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != (Keys.Control | Keys.S))
            return base.ProcessCmdKey(ref msg, keyData);

        Save();
        return true;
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
        {
            _hints.Dispose();
            foreach (var font in _fonts)
                font.Dispose();
        }

        base.Dispose(disposing);
    }
}
