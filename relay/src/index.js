// RemotePC relay — Cloudflare Worker
//
// Fa SOLO da ponte tra l'agent (sul PC) e l'app (iPhone). Non esegue nulla,
// non memorizza nulla: inoltra i messaggi da una parte all'altra.
//
// Connessione:
//   wss://<worker>/ws?pc=<PCID>&role=agent|app&token=<TOKEN>
//
// Il token viene confrontato con il secret RELAY_TOKEN del Worker
// (impostato con: wrangler secret put RELAY_TOKEN).

export default {
  async fetch(request, env) {
    const url = new URL(request.url);

    // Health check / pagina di cortesia
    if (url.pathname === "/" || url.pathname === "/health") {
      return new Response("RemotePC relay attivo", {
        status: 200,
        headers: { "content-type": "text/plain; charset=utf-8" },
      });
    }

    if (url.pathname !== "/ws") {
      return new Response("Not found", { status: 404 });
    }

    // Autenticazione: il token deve combaciare col secret del Worker.
    const token = url.searchParams.get("token") || "";
    if (!env.RELAY_TOKEN) {
      return new Response("Relay non configurato (manca RELAY_TOKEN)", { status: 500 });
    }
    if (!safeEqual(token, env.RELAY_TOKEN)) {
      return new Response("Unauthorized", { status: 401 });
    }

    const role = url.searchParams.get("role");
    if (role !== "agent" && role !== "app") {
      return new Response("Parametro 'role' mancante o non valido", { status: 400 });
    }

    if ((request.headers.get("Upgrade") || "").toLowerCase() !== "websocket") {
      return new Response("Atteso un upgrade WebSocket", { status: 426 });
    }

    // Ogni PC ha la sua "stanza" (Durable Object) identificata da pc=<PCID>.
    const pc = url.searchParams.get("pc") || "default";
    const id = env.ROOM.idFromName(pc);
    const stub = env.ROOM.get(id);
    return stub.fetch(request);
  },
};

// Confronto a tempo quasi-costante per non trapelare la lunghezza/prefisso del token.
function safeEqual(a, b) {
  if (typeof a !== "string" || typeof b !== "string") return false;
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

// --- Durable Object: una stanza = un PC ---
export class Room {
  constructor(state, env) {
    this.state = state;
    this.agents = new Set(); // socket dell'agent (il PC)
    this.apps = new Set();   // socket dell'app (iPhone)
  }

  async fetch(request) {
    const url = new URL(request.url);
    const role = url.searchParams.get("role");

    const pair = new WebSocketPair();
    const client = pair[0];
    const server = pair[1];
    server.accept();
    this._attach(role, server);

    return new Response(null, { status: 101, webSocket: client });
  }

  _attach(role, ws) {
    const own = role === "agent" ? this.agents : this.apps;
    own.add(ws);

    // Informa sullo stato dell'agent appena ci si collega / cambia.
    if (role === "app") {
      this._send(ws, { type: "relay", agentOnline: this.agents.size > 0 });
    } else {
      this._broadcast(this.apps, { type: "relay", agentOnline: true });
    }

    ws.addEventListener("message", (ev) => {
      // Heartbeat lato relay: non lo inoltriamo.
      if (typeof ev.data === "string" && ev.data === "ping") {
        try { ws.send("pong"); } catch {}
        return;
      }
      // Inoltra "as-is" alla controparte.
      const targets = role === "agent" ? this.apps : this.agents;
      for (const t of targets) {
        try { t.send(ev.data); } catch {}
      }
    });

    const cleanup = () => {
      own.delete(ws);
      if (role === "agent" && this.agents.size === 0) {
        this._broadcast(this.apps, { type: "relay", agentOnline: false });
      }
    };
    ws.addEventListener("close", cleanup);
    ws.addEventListener("error", cleanup);
  }

  _send(ws, obj) {
    try { ws.send(JSON.stringify(obj)); } catch {}
  }

  _broadcast(set, obj) {
    const s = JSON.stringify(obj);
    for (const ws of set) {
      try { ws.send(s); } catch {}
    }
  }
}
