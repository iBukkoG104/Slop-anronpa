# PI — diario di bordo della sessione Pi

Lingua di lavoro: italiano. File gemello di `OC.md`, ma per le sessioni fatte con Pi:
OC.md resta della sessione OpenCode e non lo tocco più.

## 1. Inventario dei personaggi — 2026-12-10

Su richiesta dell'autrice: i personaggi hanno un sistema d'inventario. Per ora solo il
deposito — la raccolta dalle stanze arriva quando passerà la lista degli oggetti da
distribuire (l'esempio di partenza è il kit di carpenteria nelle camere degli studenti:
martello, giravite a croce, giravite a taglio, squadra, livella).

Come sta in piedi:

| | |
| --- | --- |
| `Core/Inventory.cs` | nuovo. `Item` = record con `Id` stabile (per la madre) + `Name` leggibile (per prompt e cronaca). `Inventory` = `Add` / `Has(id)` / `Remove(id)` / `Describe()` |
| `Remove` | toglie **una** copia alla volta (la più vecchia), restituisce `Item?`, `null` se l'id non c'è — chi chiama non deve prima controllare con `Has` |
| Copie | ammesse: due martelli sono due martelli, due `Remove` per svuotare |
| `Participant.Inventory` | in `GameSession.cs`; nasce vuoto a ogni partita, per personaggio come la memoria |
| `Describe()` | «Martello, Giravite a croce» o «vuote» — pronto per i prompt quando l'inventario si racconta |

Verifica: `Scripts/Tests/InventoryChecks.cs`, registrata in `HeadlessCheck` — entrate/uscite,
ordine di descrizione, copie multiple, `Remove` su id assente, isolamento fra le tasche di
due partecipanti. `dotnet build` 0 errori, HeadlessCheck TUTTO OK.

Non toccato a posta: prompt cloud e memoria (l'inventario ancora non entra nei prompt —
si farà insieme alla raccolta); nessun commit.

## 2. Generazione di oggetti nelle stanze — 2026-12-10

Menu contestuale al tasto destro su una stanza della pianta, con per ora una voce sola:
«genera oggetto». Deciso con l'autrice: **catalogo fisso** (`Core/ItemCatalog.cs`), non
generazione casuale — l'id è la chiave per le precondizioni e le prove; il kit di
carpenteria (martello, due giraviti, squadra, livella) è il primo contenuto.

| | |
| --- | --- |
| `Core/ItemCatalog.cs` | nuovo: `All`, id stabili (`martello`, `giravite-croce`, `giravite-taglio`, `squadra`, `livella`) |
| `GameSession.ItemsIn(roomId)` | nuovo: inventario per stanza, creato al primo accesso, svuotato a ogni partita. Chiave sola perché gli id stanza sono unici (già verificato in `MapChecks`) |
| `UI/RoomMenu.cs` | nuovo: menu + sottomenu col catalogo, `ClampToScreen` puro e verificato |
| `RoomCell` | tasto destro → menu; `×N` accanto al nome, «In stanza: …» nel tooltip; callback `onGenerate` passata da `Supervision.RefreshPlan` per ridisegnare |
| `MenuChecks` | nuovo: catalogo senza id doppi, sottomenu, clamp (bordi, angoli, menu enorme → 0,0) |
| `HeadlessCheck.CheckRoomMenu` | menu costruito e montato sulla scena vera, dentro il loop delle scene (dopo la liberazione non troverebbe nulla) |

Verificato **anche dal vivo** con godot-mono-mcp: navigazione menu→selezione→supervisione,
menu aperto col cursore a (1900, 1060) resta interamente nel 1920×1080 (clamp confermato
a schermo), scelta di «Martello» dal sottomenu → `×1` sulla stanza, pianta ridisegnata.

### Bug trovato e corretto durante la verifica

`RoomCell._Ready` corre **due volte** (a mano in `Create`, e da Godot all'ingresso
nell'albero): fino a oggi era innocuo perché si limitava a `GetNode`, ma il nuovo
`GuiInput +=` collegava il segnale due volte — visto nell'output del server MCP come
«Signal 'gui_input' is already connected». Ora c'è la guardia `_wired`.

### Nota MCP per le prossime sessioni

- `game_click` vuole `x, y, button: number` (0 = sinistro), non `position` né `"left"`.
- GDScript eval: righe piatte, niente indentazione mista — un errore di parser manda il
  gioco in *debugger break* e tutti i comandi successivi vanno in timeout.
- GDScript non chiama i metodi C# del progetto da eval («Nonexistent function»): le
  verifiche di stato si fanno via UI o via headless, non via eval.
- Lo screenshot va in timeout se la finestra del gioco perde il fuoco: rilanciare
  `run_project` e rifare la navigazione.

## 3. Menu ridisegnato: Control, chiusura col clic fuori — 2026-12-10

Richiesta dell'autrice: il menu di stanza si deve chiudere col clic sinistro altrove
(quando si è sbagliato). Il tragitto per arrivarci ha rivelato una cosa misurata, che vale
più della feature: **i popup di Godot grabano tutto l'input mentre sono aperti** — né
`_Input`, né `WindowInput`, né lo stato di `Input` vedono più un clic fuori. Con gli
eventi sintetici del server MCP finisce nel nulla, e la chiusura nativa non è nemmeno
certa col mouse vero.

Decisione: il menu **non è più un PopupMenu ma un Control nella scena** — fondo
trasparente a tutta schermata (`MouseFilter.Stop`) con il pannello sopra. Il clic fuori
colpisce il fondo e chiude; il clic su una voce genera. Routing normale, deterministico
per clic veri e sintetici.

| | |
| --- | --- |
| `UI/RoomMenu.cs` | riscritto: Control a tutta schermata + `Pannello` con «Genera oggetto» e catalogo (pulsanti, niente sottomenu nativo); `ClampToScreen` resta |
| `Supervision.ShowRoomMenu` | il menu lo possiede la schermata, non la cella (una cella muore a ogni refresh); overload `(roomId, pos)` per strumenti esterni |
| `RoomCell` | perde il menu: al tasto destro richiama la callback con la stanza e il cursore |
| chiusura | il fondo chiude su `GuiInput` con pressione sinistra; la voce chiude prima di generare; `Refresh` ricostruisce la pianta |

Verifiche: `MenuChecks` (catalogo, clamp) e `CheckRoomMenu` aggiornati; **dal vivo** con
`push_input` — il percorso che una finestra fa col clic vero, fedele: apertura, chiusura
col clic fuori (verificata: il menu da visibile passa a nascosto), catalogo, generazione
di «Martello» con `×1` sul Corridoio a schermo.

## 4. `docs/stanze.json` — le stanze per gli oggetti — 2026-12-10

Per la generazione all'avvio richiesta dall'autrice: estratto da `MapData.cs` (fonte
vera, non da testo) l'elenco di tutte le **91 stanze statiche su 8 piani**, in
l'ordine di `BuildFloors`, con `oggetti: []` da riempire e senza id duplicati. Le camere
degli studenti sono un pattern (`stanza-<pacchetto>-<personaggio>`) perché nascono a
runtime. Il file è authoring: quando la generazione entrerà nel gioco andrà dentro il
progetto Godot (res:// non vede fuori da `fanganronpa-infinite-despair/`).

## 5. Grafica del menu in stile Project Zomboid — 2026-12-10

Su richiesta dell'autrice (reference: `Schermata_20261210_190735.png`), il menu di stanza
ha la veste del menu contestuale di Project Zomboid: pannello nero semi-trasparente,
intestazione «Genera oggetto» su banda appena più chiara, righe con il **nome a sinistra
e la colonna categoria a destra in azzurro** — per ora `N/A` per tutte: le categorie vere
arriveranno dal json degli oggetti.

Note di costruzione, per non rifare i passi:

- La colonna categoria **non** può essere un Label ancorato dentro il Button: i figli
  ancorati non contano nella misura minima, e il pannello taglia tutto. La riga è un
  `HBoxContainer` (nome espandibile + categoria fissa a 90px) figlio del Button, ed è
  **la riga a comandare** `CustomMinimumSize` del bottone.
- Il Button ha `Text` vuoto: il testo lo scrive il Label della riga, coi colori overrides
  (font 0.90 bianco-grigio, hover bianco pieno su `StyleBoxFlat` bianco al 10%).
- La prima prova (PopupTheme di default) era giusta come look ma senza colonna; questa è
  la versione definitiva.

Verificato dal vivo con `push_input`: apertura, catalogo con la colonna, scelta di
«Martello» (menu chiuso, `×1` sul Corridoio), chiusura col clic fuori. HeadlessCheck
TUTTO OK, build 0 errori.

## 6. Strumenti + sottomenu, e «riapri qui» col tasto destro — 2026-12-10

Chiusura della saga d'apertura, su richiesta dell'autrice:

- **Tasto destro col menu già aperto**: il fondo del menu intercetta il tasto destro e
  chi ha il menu lo trasforma in «riapri qui» — `RoomAt(pos)` trova la stanza sotto il
  cursore (elenco delle celle salvato a ogni `RefreshPlan`, perché il menu mangia
  l'evento prima della cella) e il menu si riposiziona lì; se lì sotto non c'è stanza
  (vuoto della pianta, altri pannelli) si chiude.
- **«Genera oggetto» è ora un sottomenu di «Strumenti»**: la voce radice apre il
  sottomenu al passaggio (freccia `›` come in Project Zomboid) e si richiude quando il
  cursore lascia riga e sottomenu — con la guardia sul rettangolo, perché il passaggio
  da una colonna all'altra tocca prima l'uscita e poi l'entrata.

E il sottomenu **si sistema da solo**: se a destra della radice non ci sta, si apre a
sinistra (come fa PZ); se in basso sfora, rientra (`ApriSottomenu`).

Il bug che la verifica ha tirato fuori, e che spiega anche una scomparsa mai spiegata
di prima: `CustomMinimumSize` del bottone-riga veniva letto **prima** che le label
fossero aggiunte → misura zero → pannello largo 26px (soli margini), testo «a posto»
solo perché i Control non tagliano i figli, ma hit-test e posizioni del sottomenu
sbagliati. Ora la misura si legge a costruzione finita.

Verificato dal vivo con `push_input`: apertura al passaggio, sottomenu capovolto a
sinistra col menu sul bordo destro (radice 1750 → sottomenu 1526), scelta di «Martello»
dal sottomenu capovolto, riposizionamento col tasto destro da (1750,400) a (560,550).
HeadlessCheck TUTTO OK, build 0 errori.

## 7. Testate di colonna e il bug della scomparsa — 2026-12-10

Layout richiesto dall'autrice (reference `Schermata_20261210_193145.png`): il menu radice
ha l'intestazione **«Strumenti»** con sotto la riga **«Genera oggetto ›»**, e il sottomenu
ha le **due testate di colonna «Oggetto | Categoria»** sulla stessa geometria delle righe
(`MakeTestataColonne`, stesso HBox nome-espandibile + colonna fissa a 90px, così le
colonne combacino).

**Il bug della scomparsa a intermittenza:** la chiusura del sottomenu guardava il
rettangolo della *riga* «Genera oggetto» — ma fra riga e bordo del pannello ci sono i
margini, e in quei pochi pixel il cursore è fuori dalla riga ma dentro il menu:
`MouseExited` della riga → chiusura. Andando verso il sottomenu il gesto moriva lì.
Ora la permanenza si guarda sull'**intero pannello radice** (`_panel.GetGlobalRect()`),
cui il sottomenu è adiacente al pixel: nessuna zona morta. Le uscite sono agganciate a
`_panel.MouseExited` e `_subPanel.MouseExited`, non più alla riga.

Verificato dal vivo con `push_input`, ripetendo il gesto esatto che rompeva: hover sulla
riga → uscita a destra nei margini → ingresso nel sottomenu → il sottomenu resta aperto
(`GESTO: true`) e le colonne sono a schermo come nella reference. HeadlessCheck TUTTO OK,
build 0 errori.

Nota ambiente: `JSON.parse` rompe il parser del sandbox codemode («unexpected token»),
come le arrow function — nelle verifiche si parse-a con regex/split su stringa.

## 8. «Strumenti alunno» e la griglia dell'inventario — 2026-12-10

Il menu contestuale degli studenti, stessa veste PZ del menu di stanza: **tasto destro sul
segnalino** nella pianta → header «Strumenti alunno» con la voce «Ispeziona inventario»,
che apre accanto la finestra con la **griglia degli oggetti** (GridContainer a 4 colonne,
immagine 96px sopra il nome; inventario vuoto → «Inventario vuoto»).

| | |
| --- | --- |
| `UI/MenuStile.cs` | nuovo: lo stile PZ condiviso (fondo, banda, infrastruttura riga, clamp) — stanza e alunno non copiano più l'uno dell'altro |
| `UI/StudentMenu.cs` | nuovo: fondo che chiude tutto, menu radice, finestra d'inventario clampata (a destra se ci sta, a sinistra altrimenti) |
| `UI/Marker.cs` | `OnRightClick`: il segnalino rimanda il tasto destro in alto (guardia `_wired`, la doppia `_Ready` è la trappola nota) |
| `RoomCell` | passa la callback alunno→scena quando crea i segnalini |
| `Supervision` | `ShowStudentMenu(Participant, pos)` + overload `(characterId, pos)` per gli strumenti esterni |
| `HeadlessCheck.CheckStudentMenu` | apre il menu, preme davvero la voce, pretende le celle giuste: due oggetti seminati → due celle |

L'immagine dell'oggetto: per ora **un colore pieno 256×256** generato in `StudentMenu.Icona()`,
uguale per tutti — quando arriveranno le icone PNG si carica per id lì e il resto non si tocca.

Verificato dal vivo (`push_input`): apertura per id, clic su «Ispeziona inventario» →
«Inventario di Kyoko Kirigiri / Inventario vuoto». HeadlessCheck TUTTO OK (inventario
seminato: 2 celle), build 0 errori. La raccolta vera (prendere l'oggetto dalla stanza e
metterlo nell'inventario) resta da fare: non c'è ancora modo di popolare l'inventario
di gioco, la griglia popolata si vede solo in verifica.

## 9. «Riapri qui» anche per il menu alunno — 2026-12-10

Come per il menu di stanza: col menu alunno aperto, il tasto destro altrove riposiziona
il menu sull'alunno sotto il cursore senza chiuderlo prima. `StudentMenu.OnOutsideRightClick`
→ `Supervision.StudentAt(pos)` (hit-test sui segnalini, che `RoomCell` ora registra come
coppie `(Marker, Participant)` esposte in `Segnalini`) → `ShowStudentMenu(qui, pos)`;
se lì sotto non c'è nessun alunno, il menu si chiude.

Scoperta di rilievo durante la verifica dal vivo: il tasto destro arriva **sia** al fondo
del menu **sia** al segnalino (doppio percetto), e il percorso del segnalino usava
`GetGlobalMousePosition()` — che con eventi sintetici è la posizione *vecchia* del cursore
di sistema, non quella del clic: il menu atterrava dove il mouse fisico era rimasto.
Corretto: il segnalino passa **la posizione dell'evento** (`GetGlobalRect().Position +
click.Position`); col mouse vero le due coincidono, con gli eventi sintetici ora pure.
I due percorsi diventano idempotenti.

Verifica dal vivo: riposizionamento confermato (menu spostato e vivo, `vis: true`); la
ri-verifica dell'atterraggio esatto dopo il fix è stata interrotta dal server di
interazione che si è incastro da solo (errore interno a `_cmd`/`_process`, non del gioco).
HeadlessCheck TUTTO OK, build 0 errori.

## Prossimi passi (dalla conversazione)

- L'autrice passa la lista degli oggetti → si estende `ItemCatalog.All` e la distribuzione
  nelle stanze + raccolta (stanza → `Remove` → `Add` nell'inventario del personaggio).
- Quando la raccolta c'è: inventario nel prompt (`Describe()`) e nelle prove (punto 7
  della roadmap, `Core/Evidence.cs`).
- I clic sintetici via `game_click` non raggiungono mai la GUI (niente nemmeno su un
  pulsante normale): la via fedele è `push_input` da eval, che è il percorso del clic vero.
