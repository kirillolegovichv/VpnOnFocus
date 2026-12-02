using System.Text.Json;

namespace VpnOnFocus;

internal sealed class TrayApplication : ApplicationContext
{
    private readonly SettingsForm _form;
    private readonly ContextMenuStrip _menu;
    private readonly NotifyIcon _tray;
    private readonly WindowMonitor _monitor;
    private MonitorStatus? _monitorError;
    private bool _disposed;

    public TrayApplication()
    {
        Settings? settings = null;
        string? loadError = null;
        try
        {
            settings = SettingsFile.Load();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            loadError = $"Не удалось загрузить настройки. {error.Message}";
        }

        _form = new SettingsForm(settings ?? Settings.Default, Save);
        MainForm = _form;

        _menu = new ContextMenuStrip();
        _menu.Items.Add("Настройки", null, (_, _) => ShowSettings());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Выход", null, (_, _) => ExitThread());
        _tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "VpnOnFocus", ContextMenuStrip = _menu };
        _tray.DoubleClick += (_, _) => ShowSettings();
        _tray.Visible = true;

        _form.SetStatus(loadError is null ? CurrentStatus(settings) : new MonitorStatus(loadError, true));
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
            _form.SetStatus(new MonitorStatus($"Не удалось сохранить настройки. {error.Message}", true));
            return;
        }

        _monitor.Apply(settings);
        var status = CurrentStatus(settings);
        _form.SetStatus(_monitorError ?? status with { Message = $"Настройки сохранены. {status.Message}" });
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

                _form.SetStatus(status);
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
        }

        base.Dispose(disposing);
    }
}
