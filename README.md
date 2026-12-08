# Slop-anronpa

**Danganronpa giocato da modelli di intelligenza artificiale.**

Da 6 a 32 personaggi mossi da un'IA vengono rinchiusi in una scuola e lasciati liberi di
esplorare, parlare, sospettarsi e, se le circostanze lo suggeriscono, uccidersi. Ognuno ha
una memoria sua: è lì, non nel modello, che sta l'asimmetria di informazione che fa il
gioco. Nessuno è designato assassino all'inizio: l'omicidio è **emergente**. Dopo la
scoperta di un cadavere parte l'investigazione a tempo, poi il Class Trial, dove i
sopravvissuti discutono e votano. Se individuano l'assassino, viene giustiziato solo lui;
se sbagliano, muoiono tutti gli altri e l'assassino scappa.

## Come è fatto

Il cast è mosso da due modelli con ruoli diversi:

```
   modello cloud (OpenRouter)        Rizzo-Flow (locale)         programma madre (Godot/C#)
   ─────────────────────────         ───────────────────         ──────────────────────────
   interpreta il personaggio   ──▶   traduce in numeri      ──▶  applica la policy
   e produce un pensiero             (sensori tipizzati)         e aggiorna il gioco
```

[Rizzo-Flow](https://github.com/Rizzo-AI-Academy/rizzo-flow) non genera testo: legge i
logit delle lettere di risposta e restituisce decisioni tipizzate con le probabilità.
Gira in locale, quindi quello stadio è gratuito.

**La scoperta che ha determinato l'architettura:** a Rizzo-Flow non si chiede *cosa decide*
un personaggio, ma *com'è fatta la situazione*. Misurato su due stati identici tranne che
per i testimoni presenti:

| Domanda | Da solo | Con 3 testimoni | |
| --- | ---: | ---: | --- |
| «decide di uccidere?» | 0.142 | 0.148 | piatta, inutilizzabile |
| «quanto è sorvegliata la stanza?» | 0.763 | 0.208 | reagisce 3.7× |

L'intento omicida lo calcola il programma madre combinando i sensori:
`aggressività × occasione² × pressione^1.5`, che sugli stessi due stati dà un rapporto di
**12:1**. Dettagli e metodo in [`docs/01-azioni-e-sensori.md`](docs/01-azioni-e-sensori.md).

## Struttura

```
docs/        specifiche e riferimento di progetto
probe/       banco di prova del layer Rizzo-Flow (solo stdlib Python)
fanganronpa-infinite-despair/
             il progetto Godot 4.7 + C#
```

## Avvio

Serve **godot-mono** (il binario `godot` non ha il supporto C#) e un server Rizzo-Flow
locale per la parte di decisione.

```bash
# il gioco
cd fanganronpa-infinite-despair
dotnet build
godot-mono

# verifica automatica, senza interfaccia
godot-mono --headless res://Scenes/HeadlessCheck.tscn

# il banco di prova di Rizzo-Flow (richiede `rizzo serve` attivo)
python3 probe/ab_opportunita.py
```

## Stato

Scheletro funzionante: menu, selezione dei pacchetti personaggi, schermata di supervisione
con mappa a piani e segnalini. **La simulazione non esiste ancora** — i comandi di fase
sono manuali e i personaggi non prendono decisioni.

Cosa manca, in ordine di dipendenza, è elencato in
[`docs/02-progetto-godot.md`](docs/02-progetto-godot.md), che documenta anche ogni classe,
dove intervenire e le trappole note.

## Pacchetti personaggi

I personaggi stanno in `Assets/Characters/<pacchetto>/`, con un `metadata.json`, un file
JSON per personaggio e un segnalino PNG 296×296. Aggiungere un pacchetto non richiede di
toccare il codice: viene trovato all'avvio.

Il pacchetto incluso è il cast di *Danganronpa: Trigger Happy Havoc*. Mukuro Ikusaba ha due
voci — travestita da Junko e normale — gestite da un invariante sul nome presentato: due
personaggi in partita non possono presentarsi con lo stesso nome né essere la stessa
persona.

---

Gli asset dei personaggi provengono da *Danganronpa: Trigger Happy Havoc* (Spike Chunsoft)
e sono usati a scopo dimostrativo in un progetto personale non commerciale.
