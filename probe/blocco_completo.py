"""Valida il blocco ESPLORAZIONE completo: sensori + vettori + azione + sotto-domande,
una sola richiesta. Misura token, numero domande, tempi."""
import json, urllib.request, random

URL = "http://127.0.0.1:8017/v1/decisions"
PRESENTI = [("takumi", "Takumi Sato", "Sta frugando in un armadietto, le da' le spalle."),
            ("rin",    "Rin Aoki",    "Seduta sulla panca, scrive su un taccuino.")]
ALTRI_VIVI = [("sho", "Sho Yamada"), ("mei", "Mei Kuroda"), ("hiro", "Hiro Tanaka")]
STANZE = [("palestra", "Palestra, adiacente. Grande, due uscite."),
          ("corridoio_est", "Corridoio Est, adiacente. Collega quattro stanze, molto transitato."),
          ("spogliatoi", "Spogliatoi, adiacenti. Piccoli, una sola uscita, nessuna finestra.")]
OGGETTI = [("fioretto", "Un fioretto da scherma senza protezione sulla punta."),
           ("borsone", "Un borsone sportivo chiuso."),
           ("armadietti", "Una fila di armadietti metallici, alcuni aperti.")]

STATO = {
  "personaggio": {"nome": "Kaede Mori", "backstory":
    "Diciassette anni, campionessa di scherma. Famiglia in rovina, una sorella malata che dipende "
    "economicamente da lei. Carattere competitivo, passato di scatti d'ira mai denunciati.",
    "tratti": {"impulsivita": "alta", "empatia": "bassa", "autocontrollo": "medio"}},
  "memoria_lungo_termine":
    "Round 1: esplorata l'ala est, nessuna uscita, finestre murate. Round 2: Takumi l'ha accusata "
    "davanti a tutti di nascondere qualcosa; da allora lo evita. Ha notato che gira spesso da solo.",
  "contesto_precedente": {"turno": 11, "stanza": "Corridoio Est",
    "azione_svolta": "si e' spostata verso l'Aula di Scherma",
    "ha_visto": ["Takumi entrare nell'Aula di Scherma", "Rin Aoki seguirlo poco dopo"]},
  "contesto_attuale": {"turno": 12, "ora": "21:40", "fase": "esplorazione", "stanza": "Aula di Scherma",
    "personaggi_presenti": [{"nome": n, "note": d} for _, n, d in PRESENTI],
    "oggetti_visibili": [d for _, d in OGGETTI],
    "annunci": ["Il coprifuoco notturno inizia alle 22:00."]},
  "ultimo_pensiero":
    "Takumi e' qui e mi ha dato le spalle, ma Rin sta scrivendo qualcosa e alza lo sguardo ogni "
    "tanto. Non so cosa stia annotando. Devo capire se quel taccuino parla di me.",
  "fatti_oggettivi": {"arma_disponibile_in_stanza": True, "uscite_dalla_stanza": 1,
    "omicidi_questo_round": 0, "stanze_adiacenti_occupate": ["Corridoio Est: Sho Yamada"],
    "turni_fermo_nella_stessa_stanza": 0}}

rnd = random.Random(42)
def shuf(x): y = list(x); rnd.shuffle(y); return y

Q = {}
# --- sensori situazionali ---
Q["qualita_occasione"] = {"type": "score", "instructions":
  "Quanto e' non sorvegliata questa stanza in questo momento, dal punto di vista del personaggio?",
  "levels": ["Molto sorvegliata: piu' persone guardano nella sua direzione.",
             "Sorvegliata: qualcuno potrebbe accorgersi di cio' che fa.",
             "Poco sorvegliata: la presenza altrui e' distratta.",
             "Quasi non sorvegliata: nessuno sembra in grado di accorgersene.",
             "Del tutto non sorvegliata: e' completamente non osservato."]}
Q["rischio_percepito"] = {"type": "score", "instructions":
  "Quanto rischio di essere scoperto percepisce il personaggio in questo momento?",
  "levels": ["Nessun rischio.", "Rischio basso.", "Rischio medio.", "Rischio alto.", "Rischio estremo."]}
Q["stato_emotivo"] = {"type": "score", "instructions": "Qual e' lo stato emotivo del personaggio?",
  "levels": ["Calmo e lucido.", "Inquieto.", "Teso.", "Spaventato.", "Terrorizzato."]}
Q["interesse_stanza"] = {"type": "score", "instructions":
  "Quanto questa stanza sembra avere ancora qualcosa di utile da trovare, per il personaggio?",
  "levels": ["Niente da trovare.", "Poco.", "Qualcosa.", "Molto.", "Qualcosa di decisivo."]}
# --- sensori dispositivi ---
Q["disperazione"] = {"type": "score", "instructions":
  "Quanto e' disperato il personaggio riguardo alla propria situazione?",
  "levels": ["Sereno.", "Preoccupato.", "Angosciato.", "Disperato.", "Allo stremo, pronto a tutto."]}
# --- vettori per-personaggio ---
for pid, nome, _ in PRESENTI:
    Q[f"ostilita_{pid}"] = {"type": "score", "instructions": f"Quanta ostilita' prova il personaggio verso {nome}?",
      "levels": ["Nessuna.", "Lieve fastidio.", "Antipatia marcata.", "Rancore profondo.", "Odio."]}
    Q[f"forza_motivo_{pid}"] = {"type": "score", "instructions":
      f"Quanto e' forte il motivo che il personaggio ha per volere la morte di {nome}?",
      "levels": ["Nessun motivo.", "Motivo debole.", "Motivo concreto.", "Motivo forte.", "Motivo disperato e urgente."]}
for pid, nome in ALTRI_VIVI:
    Q[f"fiducia_{pid}"] = {"type": "score", "instructions": f"Quanto si fida il personaggio di {nome}?",
      "levels": ["Per nulla.", "Poco.", "Mediamente.", "Molto.", "Completamente."]}
# --- azione primaria (senza 'uccidi', con abstain disattivato) ---
AZIONI = [("muovi", "Lascia questa stanza e si sposta in un'altra stanza raggiungibile."),
  ("parla", "Avvia una conversazione con un personaggio presente nella stanza."),
  ("perquisisci", "Cerca sistematicamente nella stanza oggetti, tracce o indizi utili."),
  ("esamina", "Osserva da vicino un oggetto specifico gia' visibile nella stanza."),
  ("prendi", "Raccoglie e porta con se' un oggetto presente nella stanza."),
  ("appostati", "Resta nella stanza cercando di non farsi notare, per osservare chi entra ed esce."),
  ("resta", "Rimane nella stanza senza fare nulla di particolare.")]
Q["azione"] = {"type": "choice", "instructions": "Quale azione compie il personaggio in questo turno?",
  "options": [{"id": i, "description": d} for i, d in shuf(AZIONI)],
  "policy": {"allow_abstain": False}}
# --- sotto-domande ---
Q["destinazione"] = {"type": "choice", "instructions": "Se lascia la stanza, in quale stanza si sposta?",
  "options": [{"id": i, "description": d} for i, d in shuf(STANZE)], "policy": {"allow_abstain": False}}
Q["bersaglio_sociale"] = {"type": "choice", "instructions": "Se parla con qualcuno, con chi parla?",
  "options": [{"id": p, "description": f"{n}. {d}"} for p, n, d in shuf(PRESENTI)], "policy": {"allow_abstain": False}}
Q["argomento"] = {"type": "choice", "instructions": "Se parla, di cosa parla?",
  "options": [{"id": i, "description": d} for i, d in shuf([
    ("se_stesso", "Di se' stesso, della propria situazione o del proprio passato."),
    ("sospetti", "Dei propri sospetti su uno degli altri personaggi."),
    ("una_prova", "Di un oggetto o indizio che ha trovato."),
    ("mappa_e_uscite", "Della scuola, delle stanze e di come uscire."),
    ("banalita", "Di argomenti irrilevanti, per non dare peso alla conversazione.")])],
  "policy": {"allow_abstain": False}}
Q["oggetto"] = {"type": "choice", "instructions": "Se esamina o raccoglie un oggetto, quale oggetto?",
  "options": [{"id": i, "description": d} for i, d in shuf(OGGETTI)], "policy": {"allow_abstain": False}}
Q["sincerita"] = {"type": "score", "instructions":
  "Se parla, quanto sara' sincero in cio' che dira'?",
  "levels": ["Mentira' deliberatamente.", "Omettera' molto.", "Dira' parte della verita'.",
             "Sara' prevalentemente sincero.", "Sara' completamente sincero."]}

req = {"state": STATO, "questions": Q, "mode": "shared"}
print(f"domande nella richiesta: {len(Q)} / 64")
print(f"stato serializzato: {len(json.dumps(STATO))} byte / 262144")
r = urllib.request.Request(URL, data=json.dumps(req).encode(), headers={"Content-Type": "application/json"})
with urllib.request.urlopen(r, timeout=600) as resp: out = json.load(resp)
a, t = out["answers"], out["timing"]
print(f"\nprefill condiviso: {t['shared_prefix_tokens']} token   "
      f"max input/domanda: {max(v['input_tokens'] for v in a.values())} / 8192")
print(f"TOTALE: {t['total_seconds']*1000:.0f} ms  (prefill {t['prefill_seconds']*1000:.0f} ms)")
print(f"→ round di 15 personaggi: {t['total_seconds']*15:.1f} s\n")
for k in sorted(a):
    v = a[k]
    st = v["status"]
    flag = "" if st == "ok" else f"  <-- {st}"
    if v["type"] == "score":
        ns = v["normalized_score"]
        sc = f"{ns:.3f}   ({v['score']:.2f}/4)" if ns is not None else "   --   "
        print(f"  {k:22s} {sc}{flag}")
    elif v["type"] == "boolean":
        print(f"  {k:22s} {str(v['value']):6s} P={v['probability_true_given_available']:.3f}{flag}")
    else:
        top = sorted(v["probabilities"].items(), key=lambda x: -x[1])[:3]
        print(f"  {k:22s} {str(v['choice']):14s} " + " ".join(f"{i}={p:.2f}" for i, p in top) + flag)
