using System.ComponentModel;
using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace VpnOnFocus;

internal sealed record MonitorStatus(string Message, bool IsError = false, bool MonitorUnavailable = false);

internal sealed class WindowMonitor : IDisposable
{
    private const uint ForegroundChanged = 0x0003;
    private const uint Restored = 0x0017;
    private const uint Destroyed = 0x8001;
    private const uint Shown = 0x8002;
    private const uint Hidden = 0x8003;
    private const uint LocationChanged = 0x800B;
    private const int HappLaunchWindowMilliseconds = 1200;
    private const int BrowserReadIntervalMilliseconds = 250;

    private readonly Thread _thread;
    private readonly Action<MonitorStatus> _report;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Dictionary<nint, WatchedWindow> _windows = new();
    private readonly BrowserAddress _browserAddress = new();
    private readonly WinEventCallback _callback;
    private Settings? _requestedSettings;
    private Settings? _settings;
    private nint _foreground;
    private BrowserFocus? _browserFocus;
    private Task<BrowserSample>? _browserRead;
    private long _nextBrowserRead;
    private VpnRequest? _pending;
    private Task? _vpnOperation;
    private VpnAction? _lastAction;
    private long _lastHappLaunch = -HappLaunchWindowMilliseconds;

    public WindowMonitor(Settings? settings, Action<MonitorStatus> report)
    {
        _requestedSettings = settings;
        _report = report;
        _callback = OnWindowEvent;
        _thread = new Thread(Run) { IsBackground = true, Name = "VPN window monitor" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void Apply(Settings settings) => Volatile.Write(ref _requestedSettings, settings);

    private void Run()
    {
        var hooks = new List<nint>();
        try
        {
            foreach (var (first, last) in new[]
                     {
                         (ForegroundChanged, ForegroundChanged), (Restored, Restored),
                         (Destroyed, Hidden), (LocationChanged, LocationChanged)
                     })
            {
                var hook = SetWinEventHook(first, last, 0, _callback, 0, 0, 0);
                if (hook == 0)
                {
                    _report(new MonitorStatus("Не удалось подписаться на события окон Windows.", true, true));
                    return;
                }

                hooks.Add(hook);
            }

            using var timer = new Timer { Interval = 125 };
            timer.Tick += (_, _) => Tick();
            timer.Start();
            Application.Run();
        }
        finally
        {
            foreach (var hook in hooks)
                UnhookWinEvent(hook);
        }
    }

    private void Tick()
    {
        if (_shutdown.IsCancellationRequested)
        {
            Application.ExitThread();
            return;
        }

        var requested = Volatile.Read(ref _requestedSettings);
        if (!ReferenceEquals(requested, _settings))
        {
            _settings = requested;
            _pending = null;
            _lastAction = null;
            _foreground = 0;
            _browserFocus = null;
            _windows.Clear();

            if (_settings?.HasRules == true)
            {
                foreach (var window in WindowCatalog.OpenWindows())
                    GetWatchedWindow(window);
            }
        }

        if (_settings?.HasRules != true)
            return;

        ObserveForeground(GetForegroundWindow());
        ObserveBrowser();
        if (_pending is not { } request || _vpnOperation is { IsCompleted: false })
            return;

        _pending = null;
        if (request.Settings.Vpn == VpnKind.Happ)
            _lastHappLaunch = Environment.TickCount64;

        var cancellation = _shutdown.Token;
        _vpnOperation = Task.Run(() => ApplyVpnAsync(request, cancellation));
    }

    private void OnWindowEvent(nint hook, uint type, nint window, int objectId, int childId, uint threadId, uint time)
    {
        if (window == 0 || objectId != 0 || childId != 0 || _settings?.HasRules != true)
            return;

        switch (type)
        {
            case ForegroundChanged:
                ObserveForeground(window);
                break;
            case Destroyed:
            case Hidden:
                _windows.Remove(window);
                if (_foreground == window)
                    ObserveForeground(0);
                break;
            case Shown:
                if (!IsIconic(window) && GetWatchedWindow(window) is { } shown)
                    Activate(shown);
                break;
            case Restored:
                if (GetWatchedWindow(window) is { } restored)
                    Activate(restored);
                break;
            case LocationChanged:
                if (_windows.TryGetValue(window, out var resized))
                {
                    var maximized = IsZoomed(window) && !IsIconic(window);
                    if (maximized && !resized.Maximized)
                        Activate(resized);

                    resized.Maximized = maximized;
                }
                break;
        }
    }

    private void ObserveForeground(nint window)
    {
        if (_foreground == window)
            return;

        _foreground = window;
        _browserFocus = null;
        if (_pending?.Browser is not null)
            _pending = null;

        if (window == 0 || IsIconic(window) || GetWatchedWindow(window, foreground: true) is not { } watched)
            return;

        if (watched.IsBrowser)
        {
            _pending = null;
            _browserFocus = new BrowserFocus(window, watched);
            _nextBrowserRead = 0;
        }
        else
        {
            Activate(watched);
        }
    }

    private void ObserveBrowser()
    {
        if (_browserRead is { IsCompleted: true } read)
        {
            _browserRead = null;
            if (read.IsCompletedSuccessfully)
                ApplyBrowserSample(read.Result);
            else
                _ = read.Exception;
        }

        var now = Environment.TickCount64;
        if (_browserFocus is not { } focus || _browserRead is not null || now < _nextBrowserRead)
            return;

        _nextBrowserRead = now + BrowserReadIntervalMilliseconds;
        _browserRead = Task.Run(() =>
        {
            var (available, domain) = _browserAddress.Read(focus.Handle, focus.Window.ProcessId);
            return new BrowserSample(focus, available, domain);
        });
    }

    private void ApplyBrowserSample(BrowserSample sample)
    {
        var focus = sample.Focus;
        if (!ReferenceEquals(focus, _browserFocus) || focus.Handle != GetForegroundWindow() ||
            focus.Window.ProcessId != WindowCatalog.ProcessId(focus.Handle))
            return;

        if (!sample.Available && (focus.HasReading || Environment.TickCount64 - focus.FocusedAt < 1000))
            return;
        if (focus.HasReading && focus.Domain == sample.Domain)
            return;

        focus.HasReading = true;
        focus.Domain = sample.Domain;
        if (_pending?.Browser is not null)
            _pending = null;

        if (sample.Domain is { } domain && SiteRules.Match(_settings!, domain) is { } action)
        {
            focus.HasSiteRule = true;
            _lastAction = action;
            _pending = new VpnRequest(_settings!, domain, action, focus);
        }
        else
        {
            focus.HasSiteRule = false;
            Activate(focus.Window, focus);
        }
    }

    private WatchedWindow? GetWatchedWindow(nint window, bool foreground = false)
    {
        var processId = WindowCatalog.ProcessId(window);
        if (_windows.TryGetValue(window, out var cached) && cached.ProcessId == processId)
            return cached;

        if (!WindowCatalog.IsAppWindow(window, processId, foreground) || WindowCatalog.Identify(window, processId) is not { } app)
            return null;

        var browser = _settings!.HasSiteRules && BrowserAddress.Supports(app);
        var disconnectRule = Array.Find(_settings.DisconnectApplications, rule => rule.Matches(app));
        var rule = disconnectRule ?? Array.Find(_settings.Applications, rule => rule.Matches(app));
        if (rule is null && !browser)
            return null;

        var action = disconnectRule is null ? VpnAction.Connect : VpnAction.Disconnect;
        var result = new WatchedWindow(processId, rule?.Name, action, IsZoomed(window), browser,
            string.Equals(Path.GetFileName(app.ExecutablePath), "Happ.exe", StringComparison.OrdinalIgnoreCase));
        _windows[window] = result;
        return result;
    }

    private void Activate(WatchedWindow window, BrowserFocus? browser = null)
    {
        if (window.AppName is null || (browser is null && (window.IsBrowser || _browserFocus?.HasSiteRule == true)))
            return;

        var now = Environment.TickCount64;
        // Opening or restoring a window can also emit a foreground and a resize event.
        if (now - window.LastActivation < 300 && _lastAction == window.Action)
            return;

        window.LastActivation = now;
        if (_settings!.Vpn == VpnKind.Happ && window.IsHapp && now - _lastHappLaunch < HappLaunchWindowMilliseconds)
            return;

        _lastAction = window.Action;
        _pending = new VpnRequest(_settings, window.AppName, window.Action, browser);
    }

    private async Task ApplyVpnAsync(VpnRequest request, CancellationToken cancellation)
    {
        MonitorStatus status;
        try
        {
            var result = await VpnClient.ApplyAsync(request.Settings, request.Action, cancellation).ConfigureAwait(false);
            status = new MonitorStatus($"{DateTime.Now:HH:mm} · {request.Source} · {result}");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException
                                      or UnauthorizedAccessException or TimeoutException)
        {
            var message = error is Win32Exception { NativeErrorCode: 1155 } && request.Settings.Vpn == VpnKind.Happ
                ? "Windows не нашла обработчик Happ. Проверьте установку Happ."
                : error.Message;
            status = new MonitorStatus($"{DateTime.Now:HH:mm} · {request.Source} · {message}", true);
        }

        if (!cancellation.IsCancellationRequested && ReferenceEquals(request.Settings, Volatile.Read(ref _requestedSettings)))
            _report(status);
    }

    public void Dispose()
    {
        _shutdown.Cancel();
        _thread.Join();
        if (_vpnOperation is null || _vpnOperation.IsCompleted)
            _shutdown.Dispose();
        else
            _ = _vpnOperation.ContinueWith(_ => _shutdown.Dispose(), TaskScheduler.Default);
    }

    private sealed record VpnRequest(Settings Settings, string Source, VpnAction Action, BrowserFocus? Browser);

    private sealed record BrowserSample(BrowserFocus Focus, bool Available, string? Domain);

    private sealed class BrowserFocus(nint handle, WatchedWindow window)
    {
        public nint Handle { get; } = handle;
        public WatchedWindow Window { get; } = window;
        public long FocusedAt { get; } = Environment.TickCount64;
        public bool HasReading { get; set; }
        public string? Domain { get; set; }
        public bool HasSiteRule { get; set; }
    }

    private sealed class WatchedWindow(uint processId, string? appName, VpnAction action, bool maximized, bool isBrowser, bool isHapp)
    {
        public uint ProcessId { get; } = processId;
        public string? AppName { get; } = appName;
        public VpnAction Action { get; } = action;
        public bool IsBrowser { get; } = isBrowser;
        public bool IsHapp { get; } = isHapp;
        public bool Maximized { get; set; } = maximized;
        public long LastActivation { get; set; } = -300;
    }

    private delegate void WinEventCallback(nint hook, uint type, nint window, int objectId, int childId,
        uint threadId, uint time);

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint module, WinEventCallback callback,
        uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint hook);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint window);
}
