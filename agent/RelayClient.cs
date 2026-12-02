using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace RemotePC;

/// <summary>
/// Mantiene la connessione WebSocket in uscita verso il relay, riconnette da sola
/// ed esegue i comandi che arrivano dall'app (elenca/chiudi finestre, spegni, riavvia).
/// </summary>
public sealed class RelayClient
{
    private readonly Config _cfg;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private ClientWebSocket? _ws;

    public RelayClient(Config cfg) => _cfg = cfg;

    /// <summary>Chiamato quando cambia lo stato (per aggiornare la tray).</summary>
    public event Action<string>? StatusChanged;

    private static readonly JsonSerializerOptions JsonOut = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task RunAsync(CancellationToken ct)
    {
        int backoff = 1;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                SetStatus("Connessione al relay…");
                using var ws = new ClientWebSocket();
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                _ws = ws;

                await ws.ConnectAsync(_cfg.AgentUri, ct);
                SetStatus("Collegato ✓ (in attesa dell'app)");
                backoff = 1;

                using var hb = StartHeartbeat(ct);
                await ReceiveLoopAsync(ws, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                SetStatus($"Disconnesso: {Short(ex.Message)} — riprovo…");
            }
            finally
            {
                _ws = null;
            }

            try { await Task.Delay(TimeSpan.FromSeconds(backoff), ct); }
            catch (OperationCanceledException) { break; }
            backoff = Math.Min(backoff * 2, 30);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        var sb = new StringBuilder();

        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            WebSocketReceiveResult res;
            sb.Clear();
            do
            {
                res = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (res.MessageType == WebSocketMessageType.Close)
                {
                    await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                    return;
                }
                if (res.MessageType == WebSocketMessageType.Text)
                    sb.Append(Encoding.UTF8.GetString(buffer, 0, res.Count));
            }
            while (!res.EndOfMessage);

            var text = sb.ToString();
            if (text.Length == 0 || text == "pong") continue;

            await HandleMessageAsync(text);
        }
    }

    private async Task HandleMessageAsync(string json)
    {
        string type;
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
            type = root.TryGetProperty("type", out var t) ? (t.GetString() ?? "") : "";
        }
        catch { return; }

        switch (type)
        {
            case "list":
            {
                var items = Win.ListWindows();
                await SendAsync(new { type = "windows", items });
                SetStatus($"Collegato ✓ (app attiva, {items.Count} finestre)");
                break;
            }
            case "close":
            {
                var id = root.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
                bool ok = Win.CloseWindow(id);
                await SendAsync(new { type = "closed", id, ok });
                break;
            }
            case "shutdown":
                await SendAsync(new { type = "ack", action = "shutdown" });
                _ = Task.Run(async () => { await Task.Delay(400); Win.Shutdown(); });
                break;
            case "restart":
                await SendAsync(new { type = "ack", action = "restart" });
                _ = Task.Run(async () => { await Task.Delay(400); Win.Restart(); });
                break;
            case "hello":
                await SendAsync(new { type = "info", host = Win.HostName });
                break;
        }
    }

    private IDisposable StartHeartbeat(CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = Task.Run(async () =>
        {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(25), cts.Token);
                    await SendRawAsync("ping");
                }
            }
            catch { /* chiusura normale */ }
        }, cts.Token);
        return cts;
    }

    private Task SendAsync(object payload) => SendRawAsync(JsonSerializer.Serialize(payload, JsonOut));

    private async Task SendRawAsync(string text)
    {
        var ws = _ws;
        if (ws is null || ws.State != WebSocketState.Open) return;
        var bytes = Encoding.UTF8.GetBytes(text);
        await _sendLock.WaitAsync();
        try
        {
            await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch { /* la connessione è caduta: ci penserà il loop di riconnessione */ }
        finally { _sendLock.Release(); }
    }

    private void SetStatus(string s) => StatusChanged?.Invoke(s);

    private static string Short(string s) => s.Length > 60 ? s[..60] + "…" : s;
}
