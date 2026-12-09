# OC — handoff della sessione OpenCode

Aggiornato al 2026-12-09. Lingua di lavoro: italiano. Questo file traccia ciò che si fa in
sessione, in ordine. Aggiornalo a ogni modifica: HANDOFF.md resta il documento di progetto,
OC.md è il diario di bordo.

## Contesto di partenza

- Repo: `Slop-anronpa`, progetto Godot 4.7 + C# in `fanganronpa-infinite-despair/`.
- Stato iniziale: build pulita, `HeadlessCheck` tutto verde. Feature `Core/GameLog.cs`
  (cronaca + dettaglio su file) **non committata**, insieme a `docs/mappa.md.bak` non tracciato.
- `CLAUDE.md`: non esiste nel repo. Gli unici sul sistema sono `~/.claude/CLAUDE.md` (solo la
  regola graphify) e `~/AI/rizzo-flow/CLAUDE.md` (altro progetto), quindi nessun contesto di
  progetto da lì.

## Cosa è stato fatto

### 1. Analisi e verifiche iniziali

- `dotnet build` → 0 errori, 0 avvisi.
- `godot-mono --headless res://Scenes/HeadlessCheck.tscn` → **TUTTO OK**, exit 0.
- Letta la partita reale del 2026-12-09 01:19 in `user://logs/`: 4 turni, 6 personaggi,
  128 righe di dettaglio, zero errori HTTP; solo 2 battute (1 scambio) e Rizzo ~40–50 s/turno.

### 2. Plugin OpenCode

- Installato globalmente `@dietrichgebert/ponytail` v5.3.3:
  `opencode plugin add @dietrichgebert/ponytail` → scritto in
  `~/.config/opencode/opencode.jsonc`, verificato con `opencode plugin list`.
- Modalità **ponytail ultra** attiva per la sessione.

### 3. Cronaca: anche i pensieri

**Prima:** `*_cronaca.txt` conteneva solo battute e annunci. I pensieri esistevano solo nel
`*_dettaglio.jsonl`.

**Ora:** la cronaca è un transcript leggibile completo. I pensieri sono marcati `(pensa)` per
non farli sembrare detti a chi era presente.

Formato:

```
[T04] Kyoko Kirigiri (pensa): Monokuma ha piazzato la trappola...
[T04] Mukuro Ikusaba → Yasuhiro Hagakure: Kirigiri. Le porte sono tutte uguali...
[T01] Monokuma: Puhuhuhu! Benvenuti, carissimi Ultimates...
```

File toccati:

- `Scripts/Core/GameLog.cs` — `Voice()` non scarta più i pensieri; prefisso per tipo
  (annuncio / `→ destinatario` / `(pensa)`); aggiornato il commento di classe.
- `Scripts/Tests/LoopChecks.cs` — `CheckRegistro` ora pretende i pensieri nella cronaca e la
  marcatura `(pensa)`.

### 4. Orologio: un turno = un'ora

**Problema osservato:** i personaggi credevano che ogni turno fosse un giorno nuovo. Causa: il
prompt non diceva mai che ore fossero e usava «è il primo giorno» / «dei giorni scorsi».

**Ora:**

- La partita parte alle **12:00**; `ClockHour = (12 + Turn - 1) % 24`.
- Il prompt utente dice: «Capitolo N, turno M. Sono le HH:00.» seguito da «Un turno è un'ora
  di gioco: la giornata continua, non ricomincia da capo.»
- Rimossi «primo giorno» e «giorni scorsi» (anche header e campo `sinossi`).

File toccati:

- `Scripts/Core/GameSession.cs` — `StartHour`, `ClockHour`.
- `Scripts/Core/PromptBuilder.cs` — `TurnContext.ClockHour`, righe nel prompt, testi della
  sinossi.
- `Scripts/Core/TurnLoop.cs` — passa `ClockHour` al contesto.

### 5. Annunci automatici a tempo

- Alle **22:00** (turno 11) Monokuma annuncia:
  «Buonasera studenti, sono le 22:00 di sera! E' ora di tornare nelle proprie camere e
  dormire, Buonanotte a tutti!»
- Alle **07:00** (turno 20) Monokuma annuncia:
  «Buongiorno ragazzi! Sono le 7:00 di mattina! Preparatevi a vivere una beeeeelllissima
  giornata!»
- Si ripetono ogni 24 turni.
- Partono in `TurnLoop.RunTurnAsync` **prima** dei pensieri, così il turno li trova già in
  memoria. Usano `GameSession.Announce`: annunci normali → memoria di tutti i vivi, cronaca,
  ritratto di Monokuma nel riquadro corrente, voce nella history.

File toccati:

- `Scripts/Core/Monokuma.cs` — costanti `Nightfall` e `Morning`.
- `Scripts/Core/GameSession.cs` — `AnnounceClock()`.
- `Scripts/Core/TurnLoop.cs` — chiamata a inizio turno.
- `Scripts/Tests/LoopChecks.cs` — `CheckOrario`: mappa oraria, annunci a 22:00 e 07:00,
  nessun annuncio alle altre ore, fatto in memoria.
- `Scripts/Tests/PromptChecks.cs` — `CheckOrario`: ora nel prompt e «un turno è un'ora»;
  aggiornato il controllo sul testo del primo turno.
- `docs/02-progetto-godot.md` — paragrafo «L'ora del giorno».

### 6. L'orario nella barra di supervisione

La sezione gialla in alto a sinistra aveva solo l'etichetta «ORARIO». Ora mostra l'ora della
partita, presa da `GameSession.ClockHour` (un turno = un'ora, si parte dalle 12:00), quindi
passa a 13:00 dopo il primo turno, 14:00 dopo il secondo, ecc. Nessun timer: si aggiorna in
`RefreshTopBar`, che gira già a ogni turno.

File toccati:

- `Scenes/Supervision.tscn` — nuovo nodo `Clock` (gruppo `Key` + `Value`) fra `Alive` e
  `Status`, stesso stile degli altri gruppi della barra.
- `Scripts/UI/Supervision.cs` — campo `_clock`, `GetNode` e una riga in `RefreshTopBar`.
- `docs/02-progetto-godot.md` — una frase nel paragrafo «L'ora del giorno».
- `~/.config/opencode/opencode.jsonc` — corretto `env` → `environment` nel server MCP godot:
  con la chiave sbagliata OpenCode non passava `GODOT_PATH`, il server partiva con
  `/usr/bin/godot` (non-mono) e nessuno script C# veniva caricato.

### 7. Modello locale: dal 4 B al 9 B

`slopanronpa:4b` (base `qwen3.5:4b`) rispondeva sempre nel formato giusto, ma i pensieri
restavano generici. Provati sul prompt vero del gioco, con gli stessi parametri del
Modelfile:

- `granite4.2:8b` → 4,7 s a caldo, JSON ok, ma verboso e piatto: scartato.
- `qwen3.5:9b` → **1,5–2 s a caldo**, JSON ok, pensieri specifici («...se la porta è già
  una tomba»). Scelto.

Il 9 B sta in 5,7 GiB, `ollama ps` dice `100% GPU`, ma sfratta Rizzo mentre pensa: sonda
Rizzo 2,59 s contro 0,93 s a scheda libera. Il `ReleaseAsync` prima delle decisioni resta
la mitigazione. Creato `slopanronpa:9b`, i modelli di prova (`slopanronpa:qwen9b`,
`slopanronpa:granite8b`) cancellati, e `model_Ollama` in `user://settings.cfg` puntato al
nuovo modello (backup della vecchia cfg in `/tmp/opencode/settings.cfg.bak`).

File toccati:

- `tools/Modelfile` — `FROM qwen3.5:9b`, stessi `num_ctx`/`num_predict`/`temperature`.
- `docs/03-modello-locale.md` — tabella dei modelli, confronto sul prompt, VRAM e sonda.
- `HANDOFF.md` — nome del modello nella sezione dei modelli locali.
- Config utente (fuori repo): `model_Ollama="slopanronpa:9b"`.

## Verifiche eseguite
- `dotnet build` → 0 errori, 0 avvisi.
- `godot-mono --headless res://Scenes/HeadlessCheck.tscn` → **EXIT=0**, `prompt: tutto ok`,
  `loop: tutto ok`, `TUTTO OK`. La costruzione di `Supervision.tscn` (745 nodi) passa dal
  `_Ready`, quindi copre anche il nuovo `GetNode` dell'orologio.
- Partita vera via server MCP (`run_project` + clic): menu → «Riempi a caso» (15 studenti) →
  «Avvia simulazione» → supervisione a `TURNO 1 / ORARIO 12:00` → «Avanza turno» → a turno
  finito `TURNO 2 / ORARIO 13:00`. Verificato anche con screenshot.
- Modelli: richiesta vera presa dal registro (`llm.richiesta`, prompt + `response_format`
  json + `reasoning_effort: none`) rifatta contro Ollama per `slopanronpa:9b` → JSON valido,
  1,5 s a caldo; `HeadlessCheck` con il 9 B in VRAM → sonda Rizzo 2,59 s, `TUTTO OK`.

## Limiti noti / prossimi passi

- `SetPhase` (investigazione/convergenza) sposta ancora `Turn` a 15/21: l'orologio salta.
  Da sistemare quando quelle fasi diventeranno reali.
- La history dei messaggi non mostra icone per nessuno: il ritratto di Monokuma appare solo
  nel riquadro della voce corrente. Un'icona anche nell'elenco è una modifica UI a parte.
- I tempi di Rizzo (~7 s/richiesta, ~44 s/turno con 6 personaggi) non sono stati indagati.
- Il server di interazione MCP è **committato nel progetto** (`Scripts/Autoload/mcp_interaction_server.gd`
  + autoload `McpInteractionServer` in `project.godot`): parte e apre la porta 9090 a ogni
  avvio, anche fuori da OpenCode. Era già così prima di questa sessione, va deciso se toglierlo.
- Le modifiche di questa sessione sono **non committate**.
