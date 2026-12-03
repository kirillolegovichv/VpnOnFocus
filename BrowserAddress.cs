using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace VpnOnFocus;

internal sealed class BrowserAddress
{
    private static readonly HashSet<string> AddressBarNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Address and search bar",
        "Search or enter web address",
        "Search or enter address",
        "SmartBox",
        "Адресная строка",
        "Адресная строка и строка поиска",
        "Адресная и поисковая строка",
        "Поиск или ввод веб-адреса",
        "Умная строка"
    };

    private nint _window;
    private uint _processId;
    private AutomationElement? _addressBar;
    private long _nextSearch;

    public static bool Supports(WindowApp app) =>
        Path.GetFileName(app.ExecutablePath).ToLowerInvariant() is "chrome.exe" or "msedge.exe" or "browser.exe";

    public (bool Available, string? Domain) Read(nint window, uint processId)
    {
        if (_window != window || _processId != processId)
        {
            _window = window;
            _processId = processId;
            _addressBar = null;
            _nextSearch = 0;
        }

        try
        {
            if (_addressBar?.Current.IsOffscreen == true)
                _addressBar = null;

            var now = Environment.TickCount64;
            if (_addressBar is null && now >= _nextSearch)
            {
                _nextSearch = now + 1000;
                var className = new StringBuilder(32);
                if (GetClassNameW(window, className, className.Capacity) != 0 &&
                    className.ToString() is "Chrome_WidgetWin_1" or "Chrome_Yandex_WidgetWin_1")
                    _addressBar = FindAddressBar(AutomationElement.FromHandle(window));
            }

            if (_addressBar is null || _addressBar.Current.HasKeyboardFocus)
                return default;

            if (_addressBar.GetCurrentPropertyValue(ValuePattern.ValueProperty, ignoreDefaultValue: true) is not string address)
                return default;

            var title = address.IndexOf(" > ", StringComparison.Ordinal);
            return (true, SiteRules.ReadDomain(title < 0 ? address : address[..title]));
        }
        catch (Exception error) when (error is ElementNotAvailableException or COMException or InvalidOperationException
                                      or ArgumentException or UnauthorizedAccessException)
        {
            _addressBar = null;
            return default;
        }
    }

    private static AutomationElement? FindAddressBar(AutomationElement root)
    {
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<(AutomationElement Element, bool InToolbar)>();
        queue.Enqueue((root, false));
        AutomationElement? toolbarEdit = null;
        var toolbarEdits = 0;

        for (var visited = 0; queue.Count > 0 && visited < 200; visited++)
        {
            var (element, inToolbar) = queue.Dequeue();
            var current = element.Current;
            var type = current.ControlType;
            if (current.IsOffscreen || type == ControlType.Document || type == ControlType.Menu || type == ControlType.TabItem)
                continue;
            if ((type == ControlType.Pane || type == ControlType.Window) &&
                current.ClassName == "Chrome_RenderWidgetHostHWND")
                continue;

            if (type == ControlType.Edit)
            {
                if (current.IsPassword)
                    continue;

                if (current.ClassName == "SmartboxEditField" || AddressBarNames.Contains(current.Name))
                    return element;

                if (inToolbar)
                {
                    toolbarEdit = element;
                    toolbarEdits++;
                }

                continue;
            }

            for (var child = walker.GetFirstChild(element); child is not null; child = walker.GetNextSibling(child))
                queue.Enqueue((child, inToolbar || type == ControlType.ToolBar));
        }

        return toolbarEdits == 1 ? toolbarEdit : null;
    }

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint window, StringBuilder className, int length);
}
