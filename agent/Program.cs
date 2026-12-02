using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace RemotePC;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "RemotePC_Agent_SingleInstance", out bool isNew);
        if (!isNew) return; // già in esecuzione

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TrayContext());
    }
}

/// <summary>App di sistema: icona nella tray, nessuna finestra. Gestisce il client del relay.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly Config _cfg;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _autostartItem;
    private readonly SynchronizationContext _ui;

    private CancellationTokenSource? _cts;

    public TrayContext()
    {
        _ui = SynchronizationContext.Current ?? new SynchronizationContext();
        _cfg = Config.Load();

        // Primo avvio: chiedi i parametri finché non sono completi (o esci).
        if (!_cfg.IsComplete && !EditSettings())
        {
            ExitThread();
            _tray = null!;
            _statusItem = null!;
            _autostartItem = null!;
            return;
        }

        _statusItem = new ToolStripMenuItem("Avvio…") { Enabled = false };
        _autostartItem = new ToolStripMenuItem("Avvia all'accensione del PC", null, (_, _) => ToggleAutostart())
        {
            Checked = AutoStart.IsEnabled,
            CheckOnClick = false,
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Impostazioni…", null, (_, _) => { if (EditSettings()) RestartClient(); }));
        menu.Items.Add(_autostartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Esci", null, (_, _) => ExitApp()));

        _tray = new NotifyIcon
        {
            Icon = MakeIcon(),
            Text = "RemotePC",
            Visible = true,
            ContextMenuStrip = menu,
        };

        RestartClient();
    }

    private void RestartClient()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var client = new RelayClient(_cfg);
        client.StatusChanged += OnStatus;
        var token = _cts.Token;
        _ = Task.Run(() => client.RunAsync(token), token);
    }

    private void OnStatus(string status) => _ui.Post(_ =>
    {
        _statusItem.Text = status;
        _tray.Text = Trunc($"RemotePC — {status}", 63);
    }, null);

    private bool EditSettings()
    {
        using var form = new SettingsForm(_cfg);
        if (form.ShowDialog() != DialogResult.OK) return false;
        if (!_cfg.IsComplete)
        {
            MessageBox.Show("Compila tutti i campi.", "RemotePC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return EditSettings();
        }
        _cfg.Save();
        return true;
    }

    private void ToggleAutostart()
    {
        bool now = !AutoStart.IsEnabled;
        AutoStart.Set(now);
        _autostartItem.Checked = AutoStart.IsEnabled;
    }

    private void ExitApp()
    {
        _cts?.Cancel();
        if (_tray is not null) _tray.Visible = false;
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _tray?.Dispose();
        }
        base.Dispose(disposing);
    }

    private static string Trunc(string s, int max) => s.Length <= max ? s : s[..max];

    // Icona disegnata al volo: pallino scuro con bordo, nessun file .ico necessario.
    private static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fill = new SolidBrush(Color.FromArgb(37, 41, 46));
            using var ring = new Pen(Color.FromArgb(120, 200, 255), 2.5f);
            g.FillEllipse(fill, 3, 3, 26, 26);
            g.DrawEllipse(ring, 3, 3, 26, 26);
            using var dot = new SolidBrush(Color.FromArgb(120, 200, 255));
            g.FillEllipse(dot, 13, 13, 6, 6);
        }
        IntPtr h = bmp.GetHicon();
        return (Icon)Icon.FromHandle(h).Clone();
    }
}

/// <summary>Avvio automatico al login tramite la chiave Run dell'utente (niente admin).</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "RemotePC";

    private static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key!.SetValue(ValueName, $"\"{ExePath}\"");
        else key!.DeleteValue(ValueName, false);
    }
}
