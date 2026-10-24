# Handoff — Simulazione multi-agente ispirata a Danganronpa (Rizzo-Flow)

Stato: progetto in fase di design, nessuna implementazione avviata. Documento di handoff per riprendere il lavoro.

## Concept

Simulazione multi-agente dove 15 modelli IA agiscono come "giocatori" in uno scenario ispirato a Danganronpa. Ogni modello IA è affiancato da un'istanza di **Rizzo-Flow** (port gratuito italiano di Jev), che funge da layer di interazione: traduce le intenzioni del personaggio in azioni concrete sulla mappa e gestisce le decisioni complesse.

## Regole di gioco

- I player sono bloccati in una scuola isolata dal mondo esterno.
- Movimento libero sulla mappa, con zone che si sbloccano progressivamente nel corso della partita.
- Obiettivo di un giocatore (l'assassino): uccidere un altro player senza essere scoperto, per vincere e scappare.
- **Trigger investigazione**: dopo un omicidio, parte una fase a tempo. Si attiva per tempo trascorso o quando un player scopre il cadavere.
- **Class Trial**: discussione, raccolta/presentazione prove, voto a maggioranza su chi è l'assassino.
- **Esiti**:
  - Voto corretto → viene giustiziato solo l'assassino.
  - Voto sbagliato → muoiono tutti gli altri, l'assassino vince e scappa.

## Mappa

- Vista dall'alto, con segnalino di posizione per stanza.
- Scartata l'idea di mappa 3D per complessità implementativa eccessiva.

## Architettura a turni

Flusso per ogni turno di ogni personaggio:

1. Il personaggio (modello IA) genera un pensiero/richiesta in formato JSON semi-strutturato.
2. Il JSON viene passato a Rizzo-Flow insieme a: background del personaggio, contesto precedente/attuale, ultimo pensiero.
3. Rizzo-Flow pesa una serie di domande discrete (es. "vuole muoversi?", "vuole uccidere?", "chi?") e restituisce una decisione in JSON.
4. Il programma "madre" del gioco legge la decisione e la applica allo stato di gioco.

## Infrastruttura

- I 15 modelli IA giocatori passano da **OpenRouter** (cloud).
- Solo **Rizzo-Flow** gira in locale.

## Decisioni tecniche aperte

- **Programma madre**: in valutazione Godot con C# (per le librerie IA disponibili) contro un altro framework più orientato alla grafica. Nessuna decisione presa.

## Prossimi passi suggeriti

- Decidere il framework per il programma madre (Godot/C# vs alternativa).
- Definire lo schema JSON esatto per pensiero del personaggio → Rizzo-Flow → decisione.
- Progettare la struttura dati della mappa (stanze, zone, sblocchi progressivi).
- Definire le regole di generazione/distribuzione delle prove per il Class Trial.
- Pianificare il loop di gioco (orchestrazione turni tra 15 agenti + gestione eventi asincroni come scoperta cadavere).

---
*Generato da Claude come riepilogo dello stato del progetto per la ripresa del lavoro.*
