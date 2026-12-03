namespace VpnOnFocus;

internal sealed class TrayApplication : ApplicationContext
{
    private readonly SettingsForm _form;
    private readonly ContextMenuStrip _menu;
    private readonly NotifyIcon _tray;
    private readonly WindowMonitor _monitor;
    private MonitorStatus? _monitorError;
    private string? _startupError;
    private bool _disposed;

    public TrayApplication(bool startInTray, Settings? settings, string? loadError)
    {
        var initialSettings = settings ?? Settings.Default;
        if (!startInTray && loadError is null)
            _startupError = WindowsStartup.Apply(initialSettings.StartWithWindows);

        _form = new SettingsForm(initialSettings, Save);
        _form.FormClosed += (_, _) => ExitThread();

        _menu = new ContextMenuStrip();
        _menu.Items.Add("Настройки", null, (_, _) => ShowSettings());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Выход", null, (_, _) => ExitThread());
        _tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "VpnOnFocus", ContextMenuStrip = _menu };
        _tray.DoubleClick += (_, _) => ShowSettings();
        _tray.Visible = true;

        SetStatus(loadError is null ? CurrentStatus(settings) : new MonitorStatus(loadError, true));
        if (startInTray)
            _ = _form.Handle;
        else
            _form.Show();

        _monitor = new WindowMonitor(settings, Report);
    }

    private void Save(Settings settings)
    {
        try
        {
            SettingsFile.Save(settings);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetStatus(new MonitorStatus($"Не удалось сохранить настройки. {error.Message}", true));
            return;
        }

        _startupError = WindowsStartup.Apply(settings.StartWithWindows);
        _monitor.Apply(settings);
        var status = CurrentStatus(settings);
        SetStatus(_monitorError ?? status with { Message = $"Настройки сохранены. {status.Message}" });
    }

    private void SetStatus(MonitorStatus status)
    {
        if (_startupError is not null)
            status = status with { Message = $"{_startupError} {status.Message}", IsError = true };

        _form.SetStatus(status);
    }

    private static MonitorStatus CurrentStatus(Settings? settings) => new(settings switch
    {
        null => "Сохраните настройки, чтобы начать мониторинг.",
        { Applications.Length: 0 } => "Мониторинг приостановлен. Выберите хотя бы одно приложение.",
        _ => "Мониторинг активен."
    });

    private void Report(MonitorStatus status)
    {
        try
        {
            _form.BeginInvoke(() =>
            {
                if (status.MonitorUnavailable)
                    _monitorError = status;

                SetStatus(status);
            });
        }
        catch (InvalidOperationException) when (_form.Disposing || _form.IsDisposed || !_form.IsHandleCreated)
        {
            // A background request can complete while the settings window is closing.
        }
    }

    private void ShowSettings()
    {
        _form.Show();
        _form.WindowState = FormWindowState.Normal;
        _form.Activate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _monitor.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _form.Dispose();
        }

        base.Dispose(disposing);
    }
}
