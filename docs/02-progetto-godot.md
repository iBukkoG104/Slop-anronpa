# 02 — Progetto Godot: struttura, API e stato dell'implementazione

Riferimento per mettere le mani sul codice. Copre cosa c'è, cosa manca, dove intervenire.

Stato: **scheletro funzionante e verificato**. Menu → selezione pacchetto → supervisione
girano end-to-end. La simulazione non esiste ancora: i comandi di fase sono manuali.

---

## Avvio

Il progetto è in `slopanronpa-infinite-despair/`. Richiede **godot-mono**, non `godot`:
il binario in PATH è la build senza C#.

```bash
cd slopanronpa-infinite-despair

dotnet build                  # compila l'assembly C#
godot-mono -e                 # apre l'editor
godot-mono                    # esegue il gioco (scena principale: MainMenu)

# verifica automatica, senza interfaccia:
godot-mono --headless res://Scenes/HeadlessCheck.tscn
```

`HeadlessCheck` controlla il caricamento dei pacchetti, l'invariante del roster su 500
estrazioni e la costruzione delle tre schermate. Esce con codice 1 se qualcosa fallisce,
quindi è usabile in CI.

| | |
| --- | ---: |
| Godot | 4.7.2 (godot-mono) |
| Target framework | net8.0 |
| SDK | Godot.NET.Sdk/4.7.2 |
| Assembly / csproj | `slopanronpa-infinite-despair` |
| Namespace radice | `Slopanronpa` |

> `project/assembly_name` in `project.godot` è stato allineato al nome del `.csproj`
> (prima era `"slopanronpa infinite despair"`, con spazi). Devono combaciare.

---

## Struttura

```
slopanronpa-infinite-despair/
├── slopanronpa-infinite-despair.csproj
├── project.godot                  autoload GameSession + scena principale
├── Assets/Characters/             i pacchetti personaggi
│   ├── dr-thh/                    metadata.json + character-code/ + character-image/
│   └── custom/                    solo file .example: ignorato dallo scanner
├── Scenes/                        quattro scene, ognuna col solo nodo radice
│   ├── MainMenu.tscn
│   ├── PackageSelect.tscn
│   ├── Supervision.tscn
│   └── HeadlessCheck.tscn
├── Shaders/grayscale.gdshader     desatura i segnalini dei deceduti
└── Scripts/
    ├── Data/                      caricamento pacchetti
    │   ├── CharacterDefinition.cs
    │   ├── CharacterPackage.cs
    │   └── PackageLoader.cs
    ├── Core/                      stato e regole
    │   ├── MapData.cs
    │   ├── RosterBuilder.cs
    │   └── GameSession.cs
    ├── UI/
    │   ├── UiTheme.cs
    │   ├── MarkerFactory.cs
    │   ├── MainMenu.cs
    │   ├── PackageSelect.cs
    │   └── Supervision.cs
    └── Tests/HeadlessCheck.cs
```

**Le scene `.tscn` contengono solo il nodo radice con lo script attaccato.** Tutta
l'interfaccia è costruita da codice in `_Ready()`. È una scelta deliberata: più facile da
leggere e versionare di un `.tscn` complesso, e modificabile senza aprire l'editor. Se in
futuro preferisci costruirle nell'editor, i metodi `Build*` sono i punti da sostituire.

---

## Flusso fra le scene

```
MainMenu ──"Gioca"──▶ PackageSelect ──"Avvia simulazione"──▶ Supervision
   ▲                       │                                      │
   └───────"Indietro"──────┘◀──────────────"Menu"─────────────────┘
```

Lo stato sopravvive ai cambi di scena nell'autoload **`GameSession`**, registrato in
`project.godot` e raggiungibile da ovunque con `GameSession.Instance`.

---

## Livello dati — i pacchetti

Un pacchetto è una cartella sotto `Assets/Characters/` con `metadata.json`,
`character-code/` e `character-image/`. Una cartella senza `metadata.json` viene ignorata
in silenzio: è il caso di `custom/`, che ne ha solo un `.example`.

### `CharacterDefinition`

Un personaggio. Gli array `name` e `ultimate` del JSON hanno due slot `[usato, vero/segreto]`.

| Proprietà | Tipo | Significato |
| --- | --- | --- |
| `Id` | string | id della voce in metadata.json (`"mukuro-disguise"`) |
| `DisplayName` | string | nome con cui si presenta — `name[0]` |
| `TrueName` | string | nome reale — `name[1]`, oppure `DisplayName` se lo slot è vuoto |
| `DisplayUltimate` | string | ultimate pubblico — `ultimate[0]` |
| `SecretUltimate` | string | ultimate segreto (Despair/Hope) — `ultimate[1]` |
| `Description` `Backstory` `Behaviour` | string | testi del personaggio |
| `ImagePath` | string | percorso `res://` del segnalino; vuoto se manca |
| `PackageId` | string | pacchetto di provenienza |
| `Tint` | Color | **colore di fondo ricavato dal PNG** |
| `Marker` | Texture2D? | texture caricata pigramente |
| `IsDisguised` | bool | `TrueName != DisplayName` |
| `ShortName` | string | primo nome, per le etichette sulla mappa |

### `CharacterPackage`

| Proprietà | Tipo | Significato |
| --- | --- | --- |
| `Id` | string | nome della cartella |
| `Name` `Description` | string | dal metadata.json |
| `DeclaredCount` | int | campo `characters` del metadata |
| `Characters` | List | voci caricate con successo |
| `Warnings` | List\<string\> | voci saltate, file mancanti, JSON invalido |
| `CountMismatch` | bool | `DeclaredCount` ≠ voci caricate |
| `IsPlayable` | bool | almeno `MinCharacters` (4) personaggi |

### `PackageLoader` — statico

| Metodo | Firma | Cosa fa |
| --- | --- | --- |
| `ScanPackages()` | `List<CharacterPackage>` | scansiona la radice, ordine alfabetico di id |
| `EnsureMarker(def)` | `void` | carica texture e ricava `Tint`; idempotente |
| `LastErrors` | `List<string>` | errori non attribuibili a un pacchetto |

**Non lancia mai eccezioni verso l'alto.** Un pacchetto scritto male perde la singola voce
e registra un avviso, invece di far cadere il gioco. È il comportamento giusto per un
sistema in cui l'utente aggiunge cartelle a mano.

Due dettagli non ovvi:

- **Caricamento immagini a due vie.** Prima prova `ResourceLoader`/`GD.Load<Texture2D>`
  (PNG importato da Godot), poi ripiega su `Image.LoadFromFile`. La seconda via serve per
  i pacchetti che l'utente aggiunge **dopo l'export**, che non sono risorse importate.
- **`Tint` è ricavato, non configurato.** `SampleBackground` campiona 36 punti su un anello
  appena dentro il bordo bianco (inset 10% del lato), scarta i pixel quasi bianchi e
  prende il colore più frequente. Il ritratto raramente tocca tutti e quattro i lati,
  quindi la moda è lo sfondo. Nessuna tabella colori da mantenere a mano.

---

## Core — regole e stato

### `RosterBuilder` — la regola Mukuro/Junko

```csharp
static List<CharacterDefinition> Build(
    CharacterPackage pkg, int size, RandomNumberGenerator rng, List<string>? log = null)
```

`DefaultRosterSize = 15`.

**Invariante:** due personaggi selezionati non possono presentarsi con lo stesso nome, né
essere la stessa persona.

Il controllo è sul **nome**, non sugli id, quindi copre da solo i tre casi richiesti e
continua a funzionare per pacchetti futuri che introducano altri travestimenti:

| Situazione | Esito |
| --- | --- |
| Junko già dentro, entra Mukuro | Mukuro forzata a `mukuro-normal` (nome duplicato) |
| Mukuro travestita dentro, entra Junko | la travestita perde il travestimento, Junko entra |
| Solo Mukuro, senza Junko | entrambe le versioni ammesse, scelta casuale |
| Le due versioni di Mukuro insieme | impossibile: stessa `TrueName` |

Verificato su 500 estrazioni (`HeadlessCheck`):

```
470x  junko=True  disguise=False normal=True
 15x  junko=False disguise=False normal=True
 13x  junko=False disguise=True  normal=False
  2x  junko=True  disguise=False normal=False
```

Mai `junko+disguise`, mai `disguise+normal`.

### `MapData`

`BuildFloors()` restituisce gli 8 piani dall'alto in basso. `Room` è un record
`(Id, Name, Cols, Rows, Elevator)`; `Cols`/`Rows` sono l'impronta nella griglia della pianta.

Piani: `scuola5` `scuola4` (bloccati) · `scuola3` `scuola2` `scuola1` · `dorm2` `dorm1` ·
`basement` (si sblocca in convergenza).

> **Le stanze sono provvisorie.** Il grafo di adiacenze — quali stanze confinano, dove sono
> le scale, quali passaggi si aprono con gli sblocchi — **non è ancora modellato**. È il
> prossimo pezzo di design, e serve sia al movimento sia al sistema degli alibi.

### `GameSession` — autoload

| Proprietà | Tipo | Note |
| --- | --- | --- |
| `Instance` | GameSession? | accesso statico |
| `Package` | CharacterPackage? | pacchetto in uso |
| `Participants` | List\<Participant\> | chi è in partita |
| `Floors` | List\<Floor\> | copia mutabile della mappa |
| `CurrentPhase` | Phase | `Exploration` `Investigation` `Convergence` `Trial` |
| `Chapter` `Turn` | int | contatori |
| `TurnsToTrial` | int | conto alla rovescia, solo in investigazione |
| `InvestigationLength` | int | denominatore della barra |
| `SetupLog` | List\<string\> | note del roster (travestimenti risolti) |
| `AliveCount` `AtElevatorCount` | int | derivati |

`Participant`: `Character`, `FloorId`, `RoomId`, `Alive`, `AtElevator`.

| Metodo | Stato |
| --- | --- |
| `StartSimulation(pkg, rosterSize)` | **segnaposto** — estrae il roster e distribuisce a caso nelle stanze sbloccate |
| `SetPhase(phase)` | **segnaposto** — in convergenza teletrasporta all'atrio invece di farceli arrivare |
| `FindFloor` `InFloor` `InRoom` | completi |

---

## UI

### `UiTheme`

Palette (`Bg` `Surface` `Border` `Text` `TextDim` `Accent` `Amber` …) e costruttori:
`Panel()` `Padded()` `MakeLabel()` `StyleButton()` `Background()`.

### `MarkerFactory`

```csharp
static Control Build(CharacterDefinition def, int size, bool dead = false)
static Control BuildWithName(CharacterDefinition def, int size, bool dead, bool showName = true)
```

Il formato dell'asset è **296×296 con bordo bianco di 20px, cioè il 6,8% del lato**.
`BorderRatio = 0.068f` e `RadiusRatio = 0.14f` ricalcolano bordo e raggio in proporzione a
ogni dimensione, invece di fissarli: così il segnalino resta leggibile da 18px a 64px senza
che il bordo mangi il viso. Senza ritratto mostra le iniziali, con il colore del testo che
si inverte secondo la luminosità del fondo.

Tre taglie in uso, definite come costanti in `Supervision`:

| Costante | px | Dove |
| --- | ---: | --- |
| `MarkerStack` | 20 | sezione dell'edificio |
| `MarkerPlan` | 34 | pianta del piano |
| `MarkerRoster` | 26 | elenco partecipanti |

I deceduti ricevono `Shaders/grayscale.gdshader` (uniform `amount` e `dim`), condiviso da
tutte le istanze.

### Le tre schermate

| Scena | Metodi principali |
| --- | --- |
| `MainMenu` | `_Ready()`, `MakePlaceholder()` — solo "Gioca" è attivo |
| `PackageSelect` | `BuildList()` `Select(pkg)` `OnStart()` — elenco, anteprima segnalini, avvisi |
| `Supervision` | `Refresh()` → `BuildTopBar()` `BuildBuilding()` `BuildPlan()` `BuildRoster()` |

`Supervision.Refresh()` ricostruisce tutto da zero a ogni cambio di fase o di piano. Va
bene a queste dimensioni; se diventerà pesante, il punto da ottimizzare è aggiornare i
nodi esistenti invece di ricrearli.

---

## Implementato vs da implementare

### Fatto

| Area | |
| --- | --- |
| Caricamento pacchetti | scansione, parsing tollerante, avvisi, `custom/` ignorato |
| Segnalini | bordo proporzionale, tint automatico dal PNG, fallback iniziali, grigio per i morti |
| Regola identità | invariante nome/persona, verificata su 500 estrazioni |
| Navigazione | tre scene, autoload, stato condiviso |
| Supervisione | sezione edificio, pianta, roster, barra di fase, vano ascensore |
| Verifica | `HeadlessCheck` eseguibile in CI |

### Da fare, in ordine di dipendenza

| # | Cosa | Dove |
| --- | --- | --- |
| 1 | **Grafo di adiacenze delle stanze** — confini, scale, sblocchi | `MapData` |
| 2 | **Memoria per personaggio** — fatti strutturati + sinossi narrativa | nuovo `Core/Memory.cs` |
| 3 | **Client OpenRouter** — 15 chiamate parallele `Task.WhenAll` | nuovo `Core/OpenRouterClient.cs` |
| 4 | **Client Rizzo-Flow** — POST a `127.0.0.1:8017/v1/decisions`, seriale | nuovo `Core/RizzoClient.cs` |
| 5 | **Loop dei turni** — fan-out cloud, fan-in Rizzo, applicazione | `GameSession` |
| 6 | **Policy dell'intento** — `aggressività × occasione² × pressione^1.5` | nuovo `Core/IntentPolicy.cs` |
| 7 | **Omicidio, tracce, prove** | nuovo `Core/Evidence.cs` |
| 8 | **Investigazione** con conto alla rovescia reale | `GameSession.SetPhase` |
| 9 | **Convergenza autonoma** + scorta a chi non arriva | `GameSession.SetPhase` |
| 10 | **Class Trial** — dibattito, prove, voto con doppio controllo | nuova scena |

Il dettaglio di 3, 4 e 6 è in [`01-azioni-e-sensori.md`](01-azioni-e-sensori.md), già
validato contro il server Rizzo-Flow reale.

---

## Dove mettere le mani

**Aggiungere un pacchetto** — crea `Assets/Characters/<id>/` con `metadata.json`,
`character-code/` e `character-image/` (PNG 296×296). Nessun codice da toccare: lo
scanner lo trova da solo e `PackageSelect` lo mostra.

**Cambiare la mappa** — `MapData.BuildFloors()`. `Cols`/`Rows` sono l'impronta nella
griglia a 6 colonne.

**Cambiare i colori** — `UiTheme`. Il colore dei personaggi no: viene dal PNG.

**Cambiare la dimensione dei segnalini** — le tre costanti in cima a `Supervision`.

**Collegare la simulazione** — `GameSession.StartSimulation` e `SetPhase` sono i due punti
di innesto. La UI legge solo lo stato, quindi si aggiorna da sola chiamando
`Supervision.Refresh()`.

---

## Trappole note

**`GridContainer` non supporta lo span.** Nella pianta una stanza larga N colonne occupa
comunque **una cella**, con una larghezza minima proporzionale (`room.Cols * 74`). Il
risultato è una griglia a blocchi, non una planimetria fedele. Per una pianta vera servirà
un layout personalizzato (`Control` con `_Notification(NotificationSortChildren)`) oppure
posizionamento assoluto.

**Il JSON dei personaggi va escapato.** `mukuro-disguise.json` conteneva virgolette non
escapate dentro `description` e veniva scartato in silenzio — il caricatore registrava
l'avviso ma il personaggio spariva dal pool. Dentro una stringa JSON le virgolette si
scrivono `\"`. Il sintomo è una voce in meno e `CountMismatch` vero.

**`godot` non è `godot-mono`.** Il binario in PATH non ha il supporto C# e aprirebbe il
progetto senza script. Il server MCP di questo progetto punta a `/usr/bin/godot-mono`.

**File JSON ed export.** I `.json` dei pacchetti non sono risorse Godot: per includerli
in una build esportata vanno aggiunti ai filtri di export
(`*.json` in "Filtri per esportare file non risorsa"). Altrimenti il gioco esportato non
trova nessun pacchetto.

**`Celestia` e `Toko` risultano `IsDisguised`.** È corretto: hanno un nome vero diverso da
quello usato. Non creano conflitti perché nessun altro si presenta con quel nome, quindi
l'invariante non interviene mai su di loro.
