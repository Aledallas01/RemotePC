# RemotePC

Controlla il tuo PC Windows da iPhone, anche fuori casa: vedi le finestre/app aperte,
le chiudi, e spegni o riavvii il PC.

Sul PC gira **un solo file** (`RemotePC.exe`) in background, senza finestre e senza
disturbare. Non apri porte sul router: l'`.exe` si collega **in uscita** a un piccolo
relay in cloud, e l'app iPhone si collega allo stesso relay. Tutto protetto da un token.

```
   iPhone (.ipa)              Cloudflare Worker                PC (RemotePC.exe)
   ┌──────────┐   wss (out)   ┌───────────────┐   wss (out)   ┌────────────────┐
   │   app    │ ────────────▶ │     relay     │ ◀──────────── │  agent, tray   │
   │  SwiftUI │ ◀──────────── │ (solo ponte)  │ ────────────▶ │  C# / .NET     │
   └──────────┘               └───────────────┘               └────────────────┘
```

Tre cartelle:

- **`relay/`** — il ponte: un Cloudflare Worker (gratis, non si spegne). Lo pubblichi una volta.
- **`agent/`** — l'agent Windows in C#. Si compila in un unico `RemotePC.exe` senza dipendenze.
- **`ios/`** — l'app iPhone (SwiftUI). L'`.ipa` si compila da sola su GitHub Actions.

> **Scegli i tuoi valori (NON metterli mai nel repo):**
> - **PC id:** un'etichetta qualsiasi per il PC (es. `casa-pc`).
> - **Token:** una stringa lunga e casuale, segreta.
>
> Devono essere **identici** in tutti e tre i punti (Worker, agent, app): il token deve
> solo combaciare ovunque. Nel codice/README usa i segnaposto `IL-TUO-PCID` e
> `IL-TUO-TOKEN`; i valori veri tienili fuori da git.

---

## 1. Relay (Cloudflare Worker) — una volta sola

Serve un account Cloudflare gratuito. Dal computer:

```powershell
cd relay
npm install
npx wrangler login
npx wrangler secret put RELAY_TOKEN
```

Quando chiede il valore del secret, incolla il **token** (`IL-TUO-TOKEN`).
Poi pubblica:

```powershell
npx wrangler deploy
```

A fine deploy Wrangler stampa l'URL, tipo
`https://remotepc-relay.TUONOME.workers.dev`. L'indirizzo per l'app/agent è lo stesso
ma con `wss://`:

```
wss://remotepc-relay.TUONOME.workers.dev
```

È in cloud: sul PC non resta nulla. Non devi mantenerlo.

---

## 2. Agent Windows — l'`.exe`

Serve [.NET SDK 10](https://dotnet.microsoft.com/download) **solo per compilarlo** (il PC
finale non ha bisogno di nulla, l'exe è self-contained).

```powershell
cd agent
dotnet publish -c Release
```

L'eseguibile esce in:

```
agent\bin\Release\net10.0-windows\win-x64\publish\RemotePC.exe
```

Copialo dove vuoi (es. `C:\RemotePC\`) e fai doppio clic. Al primo avvio chiede:

- **Indirizzo del relay:** `wss://remotepc-relay.TUONOME.workers.dev`
- **PC id:** `IL-TUO-PCID`
- **Token:** `IL-TUO-TOKEN`

Compare l'icona nella **tray** (vicino all'orologio). Clic destro → **«Avvia
all'accensione del PC»** per farlo partire da solo al login. La configurazione è salvata
in `%AppData%\RemotePC\config.json`.

---

## 3. App iPhone (`.ipa`) con GitHub Actions + AltStore

1. Metti questo progetto su un repo GitHub (vedi sotto).
2. Vai su **Actions** → workflow **«Build iOS (.ipa)»** → **Run workflow** (oppure parte da
   solo a ogni push che tocca `ios/`).
3. A fine build scarica l'artifact **`RemotePC-ipa`**: dentro c'è `RemotePC.ipa` (non firmato).
4. Installa con **AltStore** (o Sideloadly): apri AltStore sul PC, *Install from file…* →
   scegli `RemotePC.ipa`. AltStore lo firma col tuo Apple ID gratuito e lo mette sull'iPhone.

> Con Apple ID gratuito l'app va **rinnovata ogni 7 giorni** (AltServer lo fa in automatico
> se resta acceso) e puoi tenere max 3 app sideloaded. Con account a pagamento (99$/anno)
> niente limite dei 7 giorni: in quel caso si può aggiungere la firma al workflow.

Nell'app, prima schermata → **Impostazioni**: inserisci gli stessi relay / PC id / token.

### Mettere il progetto su GitHub

```powershell
cd C:\Users\aless\OneDrive\Documenti\Progetti\RemotePC
git init
git add .
git commit -m "RemotePC: agent, relay e app iOS"
gh repo create RemotePC --private --source . --push
```

---

## Cosa puoi fare dall'app

| Azione | Come |
|---|---|
| **Vedere le finestre aperte** | Elenco automatico, trascina giù per aggiornare. |
| **Chiudere una finestra** | Scorri la riga verso sinistra → **Chiudi**. |
| **Spegnere / riavviare** | Pulsanti in basso, con conferma. |

Il pallino in alto a sinistra: 🟢 PC online · 🟠 relay ok ma PC spento/agent non attivo ·
🔴 relay non raggiungibile.

---

## Sicurezza

- Nessuno si collega senza il **token**: il Worker rifiuta (401) ogni connessione con token
  sbagliato. Trattalo come una password, non condividerlo.
- Il traffico è **cifrato TLS** fino a Cloudflare e in uscita dal PC (connessione in uscita,
  nessuna porta aperta sul router).
- Il relay **non memorizza nulla**: inoltra e basta. Non esegue comandi.
- Chi ha relay + PC id + token può spegnere/chiudere finestre sul tuo PC: usalo solo tu.
  Per cambiare il token: `npx wrangler secret put RELAY_TOKEN` e aggiorna agent e app.

---

## Limiti noti (prima versione)

- «Finestre aperte» = le finestre principali delle app (stile Alt+Tab), non le singole
  schede interne di un browser.
- Lo spegnimento è «pulito»: se un'app ha modifiche non salvate può bloccarlo, come un
  normale *Arresta il sistema*.
- L'app iOS lavora in primo piano; in background si disconnette e si ricollega alla riapertura.

## Prossimi passi possibili

- Notifiche push, avvio di app, screenshot del desktop, singole schede del browser,
  più PC nella stessa app.
