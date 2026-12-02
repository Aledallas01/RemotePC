using System.ComponentModel;

namespace RemotePC;

/// <summary>Finestra per inserire relay, PC id e token. Compare al primo avvio.</summary>
public sealed class SettingsForm : Form
{
    private readonly TextBox _relay = new() { Width = 360 };
    private readonly TextBox _pcId = new() { Width = 360 };
    private readonly TextBox _token = new() { Width = 360 };

    public Config Result { get; }

    public SettingsForm(Config cfg)
    {
        Result = cfg;
        Text = "RemotePC — Impostazioni";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(420, 260);

        _relay.Text = cfg.RelayWsBase;
        _pcId.Text = cfg.PcId;
        _token.Text = cfg.Token;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 1,
            RowCount = 7,
            AutoSize = true,
        };

        layout.Controls.Add(Label("Indirizzo del relay (es: wss://remotepc-relay.tuonome.workers.dev)"));
        layout.Controls.Add(_relay);
        layout.Controls.Add(Label("PC id (deve combaciare con quello impostato nell'app)"));
        layout.Controls.Add(_pcId);
        layout.Controls.Add(Label("Token segreto (uguale ovunque: Worker, agent, app)"));
        layout.Controls.Add(_token);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        var ok = new Button { Text = "Salva", DialogResult = DialogResult.OK, Width = 90 };
        var cancel = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, Width = 90 };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons);

        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;

        ok.Click += (_, _) =>
        {
            Result.RelayWsBase = _relay.Text.Trim();
            Result.PcId = _pcId.Text.Trim();
            Result.Token = _token.Text.Trim();
        };
    }

    private static Label Label(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(0, 8, 0, 2),
    };

    [EditorBrowsable(EditorBrowsableState.Never)]
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _relay.Dispose(); _pcId.Dispose(); _token.Dispose(); }
        base.Dispose(disposing);
    }
}
