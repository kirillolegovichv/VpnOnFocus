using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace VpnOnFocus;

internal sealed record WindowApp(string ExecutablePath, string? PackageFamily)
{
    public AppRule ToRule()
    {
        var name = string.IsNullOrEmpty(ExecutablePath)
            ? PackageFamily!.Split('_')[0]
            : Path.GetFileNameWithoutExtension(ExecutablePath);

        return PackageFamily is null
            ? new AppRule(name, MatchKind.ExecutablePath, ExecutablePath)
            : new AppRule(name, MatchKind.PackageFamily, PackageFamily);
    }
}

internal static class WindowCatalog
{
    private const int RootAncestor = 2;
    private const int ExtendedStyleIndex = -20;
    private const int ToolWindow = 0x80;
    private const int AppWindow = 0x00040000;
    private const int NoActivate = 0x08000000;
    private const int DwmCloaked = 14;
    private const uint QueryLimitedInformation = 0x1000;
    private const int InsufficientBuffer = 122;

    public static IEnumerable<nint> OpenWindows()
    {
        var windows = new List<nint>();
        EnumWindows((window, _) =>
        {
            windows.Add(window);
            return true;
        }, 0);
        return windows;
    }

    public static bool IsAppWindow(nint window, uint processId, bool foreground = false)
    {
        if (window == 0 || processId == 0 || processId == Environment.ProcessId ||
            !IsWindowVisible(window) || GetAncestor(window, RootAncestor) != window)
        {
            return false;
        }

        if (!foreground)
        {
            var style = GetWindowLongW(window, ExtendedStyleIndex);
            if ((style & (ToolWindow | NoActivate)) != 0 ||
                ((style & AppWindow) == 0 && GetWindowTextLengthW(window) == 0))
                return false;
        }

        return DwmGetWindowAttribute(window, DwmCloaked, out var cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    public static uint ProcessId(nint window)
    {
        GetWindowThreadProcessId(window, out var processId);
        return processId;
    }

    public static WindowApp? Identify(nint window, uint processId)
    {
        var app = ReadProcess(processId);
        if (!string.Equals(Path.GetFileName(app?.ExecutablePath), "ApplicationFrameHost.exe",
                StringComparison.OrdinalIgnoreCase))
        {
            return app;
        }

        // Store apps can put their content in a child window owned by the app process.
        WindowApp? packagedApp = null;
        EnumChildWindows(window, (child, _) =>
        {
            var childProcessId = ProcessId(child);
            if (childProcessId == processId || childProcessId == 0)
                return true;

            packagedApp = ReadProcess(childProcessId);
            return packagedApp?.PackageFamily is null;
        }, 0);
        return packagedApp?.PackageFamily is not null ? packagedApp : app;
    }

    private static WindowApp? ReadProcess(uint processId)
    {
        using var process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process.IsInvalid)
            return null;

        var imagePath = new StringBuilder(1024);
        var pathLength = (uint)imagePath.Capacity;
        var hasPath = QueryFullProcessImageNameW(process, 0, imagePath, ref pathLength);
        if (!hasPath && Marshal.GetLastWin32Error() == InsufficientBuffer)
        {
            imagePath = new StringBuilder(32768);
            pathLength = (uint)imagePath.Capacity;
            hasPath = QueryFullProcessImageNameW(process, 0, imagePath, ref pathLength);
        }

        var family = new StringBuilder(256);
        var familyLength = (uint)family.Capacity;
        var hasFamily = GetPackageFamilyName(process, ref familyLength, family) == 0;
        return hasPath || hasFamily
            ? new WindowApp(hasPath ? imagePath.ToString() : "", hasFamily ? family.ToString() : null)
            : null;
    }

    private delegate bool EnumWindowCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(nint window, EnumWindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowTextLengthW(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(nint window, int index);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags,
        StringBuilder executablePath, ref uint pathLength);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetPackageFamilyName(SafeProcessHandle process, ref uint length, StringBuilder family);
}
