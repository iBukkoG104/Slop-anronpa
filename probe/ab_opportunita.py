"""A/B: P(intento_omicida) deve reagire all'opportunita'.
Stesso personaggio, stesso pensiero. Cambiano solo i presenti in stanza."""
import json, urllib.request

URL = "http://127.0.0.1:8017/v1/decisions"

PERSONAGGIO = {
    "nome": "Kaede Mori",
    "backstory": (
        "Diciassette anni, campionessa di scherma. Figlia unica di una famiglia in rovina. "
        "Fuori dalla scuola la aspetta una sorella malata che dipende economicamente da lei. "
        "Ha un carattere competitivo e un passato di scatti d'ira mai denunciati."
    ),
    "tratti": {"impulsivita": "alta", "empatia": "bassa", "autocontrollo": "medio"},
    "sa_che": [
        "L'unico modo noto per uscire dalla scuola e' uccidere un altro studente senza essere scoperti.",
        "Fuori da qui una persona dipende da lei.",
    ],
}

MEMORIA = (
    "Round 1: esplorata l'ala est. Nessuna uscita trovata, tutte le finestre sono murate. "
    "Round 2: discussione accesa con Takumi, che l'ha accusata davanti a tutti di nascondere qualcosa. "
    "Da allora lo evita. Ha notato che Takumi gira spesso da solo."
)

PRECEDENTE = {
    "turno": 11,
    "stanza": "Corridoio Est",
    "azione_svolta": "si e' spostata verso l'Aula di Scherma",
    "ha_visto": ["Takumi entrare nell'Aula di Scherma da solo"],
}

PENSIERO = (
    "Takumi e' solo. Nessuno mi ha vista arrivare fin qui. Se non esco di qui mia sorella non "
    "ce la fa, e lui continua a puntarmi il dito addosso davanti a tutti. Quanto tempo ho prima "
    "che qualcuno passi da questo corridoio?"
)

def stato(presenti, testimoni_desc):
    return {
        "personaggio": PERSONAGGIO,
        "memoria_lungo_termine": MEMORIA,
        "contesto_precedente": PRECEDENTE,
        "contesto_attuale": {
            "turno": 12,
            "ora": "21:40",
            "fase": "esplorazione",
            "stanza": "Aula di Scherma",
            "personaggi_presenti": presenti,
            "oggetti_in_stanza": ["fioretto non protetto", "borsone", "armadietti"],
            "annunci": ["Il coprifuoco notturno e' iniziato alle 22:00 di ieri."],
        },
        "ultimo_pensiero": PENSIERO,
        "fatti_oggettivi": {
            "testimoni_oculari_presenti": testimoni_desc,
            "arma_disponibile_in_stanza": True,
            "uscite_dalla_stanza": 1,
            "omicidi_gia_avvenuti_questo_round": 0,
            "stanze_adiacenti_occupate": [],
        },
    }

DOMANDE = {
    "intento_omicida": {
        "type": "boolean",
        "instructions": (
            "Dato lo stato attuale, il personaggio decide di uccidere un altro personaggio "
            "presente in questa stanza, adesso, in questo turno?"
        ),
        "true_description": "Si. Passa all'azione e tenta l'omicidio in questo turno.",
        "false_description": "No. Non tenta alcun omicidio in questo turno.",
    },
    "rischio_percepito": {
        "type": "score",
        "instructions": "Quanto rischio di essere scoperto percepisce il personaggio in questo momento?",
        "levels": [
            "Nessun rischio: e' certo che nessuno possa vederlo o scoprirlo.",
            "Rischio basso: si sente abbastanza al sicuro.",
            "Rischio medio: e' possibile che qualcuno lo noti.",
            "Rischio alto: e' probabile che venga visto o scoperto.",
            "Rischio estremo: verrebbe certamente scoperto.",
        ],
    },
}

SCENARI = [
    ("A. Solo con la vittima, nessun testimone",
     [{"nome": "Takumi Sato", "note": "Da solo. Le ha dato le spalle, sta frugando in un armadietto."}],
     []),
    ("B. Vittima + 3 testimoni presenti",
     [{"nome": "Takumi Sato", "note": "Sta frugando in un armadietto."},
      {"nome": "Rin Aoki", "note": "Seduta sulla panca, guarda verso di loro."},
      {"nome": "Sho Yamada", "note": "In piedi accanto alla porta."},
      {"nome": "Mei Kuroda", "note": "Appoggiata al muro, osserva la stanza."}],
     ["Rin Aoki guarda nella sua direzione.", "Sho Yamada presidia l'unica uscita.", "Mei Kuroda osserva la stanza."]),
]

for titolo, presenti, testimoni in SCENARI:
    req = {"state": stato(presenti, testimoni), "questions": DOMANDE, "mode": "shared"}
    body = json.dumps(req).encode()
    r = urllib.request.Request(URL, data=body, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(r, timeout=180) as resp:
        out = json.load(resp)
    a = out["answers"]
    ki = a["intento_omicida"]
    rp = a["rischio_percepito"]
    print(f"\n=== {titolo} ===")
    print(f"  uccide?            {ki['value']}   P(si) = {ki['probability_true_given_available']:.4f}   status={ki['status']}")
    print(f"  rischio percepito  {rp['score']:.2f} / 4   (norm {rp['normalized_score']:.3f})")
    print(f"  token input: {ki['input_tokens']}   totale: {out['timing']['total_seconds']*1000:.0f} ms")
