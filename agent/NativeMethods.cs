using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RemotePC;

public sealed record WindowInfo(string Id, string Title, string App);

/// <summary>Enumerazione e controllo delle finestre + spegnimento/riavvio.</summary>
public static partial class Win
{
    // --- P/Invoke ---

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowText(IntPtr hWnd, [Out] char[] lpString, int nMaxCount);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowTextLength(IntPtr hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassName(IntPtr hWnd, [Out] char[] lpClassName, int nMaxCount);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int value, int size);

    private const uint GW_OWNER = 4;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_EX_APPWINDOW = 0x00040000;
    private const int DWMWA_CLOAKED = 14;
    private const uint WM_CLOSE = 0x0010;

    /// <summary>Elenca le finestre top-level visibili, stile Alt+Tab.</summary>
    public static List<WindowInfo> ListWindows()
    {
        var result = new List<WindowInfo>();
        var seen = new HashSet<IntPtr>();

        EnumWindows((hWnd, _) =>
        {
            try
            {
                if (!IsAltTabWindow(hWnd)) return true;
                if (!seen.Add(hWnd)) return true;

                string title = GetText(hWnd);
                if (string.IsNullOrWhiteSpace(title)) return true;

                result.Add(new WindowInfo(
                    Id: ((long)hWnd).ToString(),
                    Title: title,
                    App: GetProcessName(hWnd)));
            }
            catch { /* finestra sparita durante l'enumerazione */ }
            return true;
        }, IntPtr.Zero);

        return result
            .OrderBy(w => w.App, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Chiude una finestra (WM_CLOSE, come premere la X).</summary>
    public static bool CloseWindow(string id)
    {
        if (!long.TryParse(id, out long raw)) return false;
        var hWnd = new IntPtr(raw);
        return PostMessageW(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public static string HostName => Environment.MachineName;

    public static void Shutdown() => RunShutdown("/s /t 0");
    public static void Restart() => RunShutdown("/r /t 0");

    private static void RunShutdown(string args)
    {
        var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var psi = new ProcessStartInfo(Path.Combine(sys, "shutdown.exe"), args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        Process.Start(psi);
    }

    // --- Helper ---

    private static bool IsAltTabWindow(IntPtr hWnd)
    {
        if (!IsWindowVisible(hWnd)) return false;
        if (GetWindowTextLength(hWnd) == 0) return false;

        // Niente finestre cloaked (UWP in background, ecc.)
        if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        long ex = (long)GetWindowLongPtr(hWnd, GWL_EXSTYLE);
        bool toolWindow = (ex & WS_EX_TOOLWINDOW) != 0;
        bool appWindow = (ex & WS_EX_APPWINDOW) != 0;

        // Ha un proprietario? Allora non è una finestra principale (a meno di APPWINDOW).
        IntPtr owner = GetWindow(hWnd, GW_OWNER);
        if (owner != IntPtr.Zero && !appWindow) return false;
        if (toolWindow) return false;

        // Scarta i gusci interni delle UWP.
        string cls = GetClass(hWnd);
        if (cls is "Windows.UI.Core.CoreWindow") return false;

        return true;
    }

    private static string GetText(IntPtr hWnd)
    {
        int len = GetWindowTextLength(hWnd);
        if (len <= 0) return "";
        var buf = new char[len + 1];
        int n = GetWindowText(hWnd, buf, buf.Length);
        return new string(buf, 0, n);
    }

    private static string GetClass(IntPtr hWnd)
    {
        var buf = new char[256];
        int n = GetClassName(hWnd, buf, buf.Length);
        return new string(buf, 0, n);
    }

    private static string GetProcessName(IntPtr hWnd)
    {
        try
        {
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == 0) return "";
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return ""; }
    }
}
