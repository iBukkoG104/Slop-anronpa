// Pilota il gioco via godot-mcp e verifica la chat privata: flusso reale da utente.
// Uso: node tools/verifica-chat.mjs [percorsoProgetto]
// Lancia il gioco, arriva alla Supervisione, fa il tasto destro su uno studente,
// apre la chat, manda due righe, salva uno screenshot e i log.
//
// Nota: i click sintetici vanno preceduti da un InputEventMouseMotion sul punto, o
// Godot non ha mouse_focus lì e il bottone cade nel vuoto. E il wrapper di game_eval
// prepone un TAB a ogni riga: lo snippet deve restare indentato a tab.
import { spawn } from 'node:child_process';
import { writeFileSync, readdirSync, readFileSync } from 'node:fs';

const PROGETTO = process.argv[2] ?? '/home/alexandra/AI/Slop-anronpa/fanganronpa-infinite-despair';
const DUMP = '/tmp/verifica-chat';

const server = spawn('godot-mcp', [], {
  env: { ...process.env, GODOT_PATH: '/usr/bin/godot-mono', GODOT_MCP_ALLOWED_DIRS: '/home/alexandra/AI' },
  stdio: ['pipe', 'pipe', 'pipe'],
});
server.stderr.on('data', d => process.stderr.write('[server] ' + d.toString().trim() + '\n'));

let buf = '';
const attesa = new Map();
let prossimo = 1;
server.stdout.on('data', d => {
  buf += d.toString();
  let i;
  while ((i = buf.indexOf('\n')) >= 0) {
    const riga = buf.slice(0, i).trim();
    buf = buf.slice(i + 1);
    if (!riga) continue;
    let msg;
    try { msg = JSON.parse(riga); } catch { continue; }
    if (msg.id != null && attesa.has(msg.id)) {
      attesa.get(msg.id)(msg);
      attesa.delete(msg.id);
    }
  }
});

function rpc(method, params = {}, timeoutMs = 30000) {
  const id = prossimo++;
  return new Promise((resolve, reject) => {
    const t = setTimeout(() => {
      if (attesa.has(id)) { attesa.delete(id); reject(new Error(`timeout: ${method}`)); }
    }, timeoutMs);
    attesa.set(id, msg => { clearTimeout(t); resolve(msg); });
    server.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n');
  });
}

async function tool(nome, args = {}, timeoutMs = 30000) {
  const res = await rpc('tools/call', { name: nome, arguments: args }, timeoutMs);
  if (res.error) throw new Error(`${nome}: ${JSON.stringify(res.error)}`);
  return res.result;
}

async function gd(code, timeoutMs = 30000) {
  const aTab = code.replace(/^((?: {2})+)/gm, s => '\t'.repeat(s.length / 2));
  const res = await tool('game_eval', { code: aTab }, timeoutMs);
  const raw = (res.content ?? []).filter(c => c.type === 'text').map(c => c.text).join('\n');
  // Il server rilancia il JSON del protocollo di gioco come testo: {"id":N,"result":...}.
  try {
    const parsed = JSON.parse(raw);
    if (parsed && parsed.error) return 'ERRORE: ' + parsed.error;
    const val = parsed?.result;
    return typeof val === 'string' ? val : JSON.stringify(val);
  } catch { return raw; }
}

const dormi = ms => new Promise(r => setTimeout(r, ms));
const testo = res => (res.content ?? []).filter(c => c.type === 'text').map(c => c.text).join('\n');

async function main() {
  await rpc('initialize', {
    protocolVersion: '2024-11-05',
    capabilities: {},
    clientInfo: { name: 'verifica-chat', version: '1.0' },
  });
  server.stdin.write(JSON.stringify({ jsonrpc: '2.0', method: 'notifications/initialized' }) + '\n');

  console.log('== run_project');
  console.log(testo(await tool('run_project', { projectPath: PROGETTO })));
  await dormi(8000);
  console.log('scena:', await gd(`return String(get_tree().current_scene.name)`));

  console.log('== menu principale → PlayButton');
  console.log(await gd(`
    var b = get_tree().current_scene.find_child("PlayButton", true, false)
    if b == null: return "NO PlayButton"
    b.emit_signal("pressed")
    return "ok"`));
  await dormi(2500);

  console.log('== PackageSelect → FillButton + StartButton');
  console.log(await gd(`
    var f = get_tree().current_scene.find_child("FillButton", true, false)
    if f == null: return "NO FillButton"
    f.emit_signal("pressed")
    await get_tree().process_frame
    var s = get_tree().current_scene.find_child("StartButton", true, false)
    if s == null: return "NO StartButton"
    s.emit_signal("pressed")
    return "ok"`));
  await dormi(4500);
  console.log('scena:', await gd(`return String(get_tree().current_scene.name)`));

  console.log('== tasto destro su un segnalino in una RoomCell (game_click)');
  let aperto = false;
  let esitoClick = '';
  for (let tentativo = 0; tentativo < 4 && !aperto; tentativo++) {
    const punto = await gd(`
      var sup = get_tree().current_scene
      var menu = sup.find_child("StudentMenu", true, false)
      if menu != null and menu.visible: return "GIA_APERTO"
      var celle = []
      for c in sup.find_children("*", "PanelContainer", true, false):
          var s = c.get_script()
          if s != null and (s.get_global_name() == "RoomCell" or s.resource_path.ends_with("RoomCell.cs")):
              celle.append(c)
      if celle.is_empty(): return "NESSUNA CELLA"
      var marcatori = []
      for cella in celle:
          for m in cella.find_children("*", "VBoxContainer", true, false):
              var sm = m.get_script()
              if sm != null and (sm.get_global_name() == "Marker" or sm.resource_path.ends_with("Marker.cs")):
                  if m.is_visible_in_tree(): marcatori.append(m)
      if marcatori.size() <= ${tentativo}: return "FINITI"
      var m2 = marcatori[${tentativo}]
      var cornice = m2.get_node_or_null("Frame")
      var p: Vector2 = (cornice if cornice != null else m2).get_global_rect().get_center()
      return str(p.x) + "," + str(p.y)`);
    if (punto === 'GIA_APERTO') { aperto = true; esitoClick = 'menu già aperto'; break; }
    if (punto === 'FINITI') { esitoClick = 'finiti i segnalini in celle'; break; }
    if (!punto.includes(',')) { esitoClick = punto; break; }

    const [x, y] = punto.split(',').map(Number);
    // Motion sulla stessa pipeline del server: senza hover il bottone non ha mouse_focus.
    await gd(`
      var moto = InputEventMouseMotion.new()
      moto.position = Vector2(${x}, ${y})
      moto.global_position = Vector2(${x}, ${y})
      Input.parse_input_event(moto)
      return "moto ok"`);
    await tool('game_click', { x, y, button: 2 });
    await dormi(400);

    const stato = await gd(`
      var menu = get_tree().current_scene.find_child("StudentMenu", true, false)
      return "menu visibile: " + str(menu != null and menu.visible)`);
    if (stato.includes('true')) {
      aperto = true;
      esitoClick = `aperto al tentativo ${tentativo + 1} su (${x}, ${y})`;
    } else {
      esitoClick = `tentativo ${tentativo + 1} su (${x}, ${y}): ${stato}`;
    }
  }
  console.log(esitoClick);

  if (!aperto) {
    // Ripiego: la via ufficiale per gli strumenti esterni, con un id letto dal log a
    // disco che GameLog scrive all'avvio della partita (righe con "id" del roster).
    console.log('== ripiego: ShowStudentMenu(id) con id dal dettaglio.jsonl');
    const dirLog = process.env.HOME + '/.local/share/godot/app_userdata/fanganronpa infinite despair/logs';
    const ultimo = readdirSync(dirLog).filter(f => f.endsWith('_dettaglio.jsonl')).sort().pop();
    const righe = readFileSync(`${dirLog}/${ultimo}`, 'utf8').split('\n');
    let id = null;
    for (const r of righe) {
      const m = r.match(/"id"\s*:\s*"([^"]+)"/);
      if (m) { id = m[1]; break; }
    }
    console.log('id dal log:', id ?? 'NON TROVATO');
    if (id) {
      esitoClick = await gd(`
        var sup = get_tree().current_scene
        sup.call("ShowStudentMenu", "${id}", Vector2(640, 360))
        var menu = sup.find_child("StudentMenu", true, false)
        return "menu visibile: " + str(menu != null and menu.visible)`);
      aperto = esitoClick.includes('true');
      console.log(esitoClick);
    }
  }

  console.log('== voce Informazioni → finestra + tab Salute');
  console.log(await gd(`
    var menu = get_tree().current_scene.find_child("StudentMenu", true, false)
    if menu == null or not menu.visible: return "NO StudentMenu"
    var riga = menu.find_child("Info", true, false)
    if riga == null: return "NO riga Info"
    riga.emit_signal("pressed")
    var fin = menu.find_child("Informazioni", true, false)
    if fin == null or not fin.visible: return "finestra non visibile"
    var tab = fin.find_child("TabSalute", true, false)
    if tab == null: return "NO tab Salute"
    tab.emit_signal("pressed")
    return "tab salute aperta"`));
  await dormi(800);
  const shotSalute = await tool('game_screenshot', {}, 30000);
  const imgSalute = (shotSalute.content ?? []).find(c => c.type === 'image');
  if (imgSalute) {
    writeFileSync(`${DUMP}-salute.png`, Buffer.from(imgSalute.data, 'base64'));
    console.log(`salvata in ${DUMP}-salute.png`);
  } else console.log('nessuna immagine:', JSON.stringify(shotSalute).slice(0, 200));

  console.log('== StudentMenu → voce messaggio');
  console.log(await gd(`
    var menu = get_tree().current_scene.find_child("StudentMenu", true, false)
    if menu == null or not menu.visible: return "NO StudentMenu"
    var riga = menu.find_child("Messaggio", true, false)
    if riga == null: return "NO riga Messaggio"
    if riga.disabled: return "riga Messaggio disattivata (morto?)"
    riga.emit_signal("pressed")
    return "titolo menu: " + menu.find_children("*", "Label", true, false)[0].text`));
  await dormi(1500);

  console.log('== ChatWindow aperta');
  console.log(await gd(`
    var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
    if chat == null: return "NO ChatWindow"
    if not chat.visible: return "chat non visibile"
    var conv = chat.find_child("Conversazione", true, false).text
    return "titolo: " + chat.title + " | conversazione: " + conv`));

  console.log('== prima riga');
  console.log(await gd(`
    var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
    if chat == null or not chat.visible: return "chat non visibile: niente invio"
    var input = chat.find_child("Input", true, false)
    input.text = "Salve, tutto bene?"
    input.emit_signal("text_changed", input.text)
    var invia = chat.find_child("Invia", true, false)
    if invia.disabled: return "INVIA ancora spento con la riga scritta"
    invia.emit_signal("pressed")
    return "inviata"`));
  await dormi(1500);

  console.log('== nomi al posto dei turni');
  console.log(await gd(`
    var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
    var conv = chat.find_child("Conversazione", true, false).text
    var con_nomi = str(conv.contains("Monokuma:"))
    var con_turni = str(conv.contains("T1"))
    return "Monokuma come mittente: " + con_nomi + " | numero di turno ancora presente: " + con_turni`));

  console.log('== attesa risposta del personaggio (un modello locale può metterci più di un minuto)');
  const titolo = await gd(`return get_tree().current_scene.find_child("ChatWindow", true, false).title`);
  const nome = String(titolo).replace('Chat privata con ', '').trim();
  let risposta = false;
  for (let i = 0; i < 20 && !risposta; i++) {
    await dormi(3000);
    const conv = await gd(`
      var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
      return chat.find_child("Conversazione", true, false).text`);
    if (String(conv).includes(nome + ':')) risposta = true;
  }
  console.log(risposta ? `risposta di ${nome} arrivata` : `risposta NON arrivata entro 60s (provider non configurato, o lento, o spento)`);

  console.log('== dopo la prima risposta');
  console.log(await gd(`
    var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
    if chat == null: return "NO ChatWindow"
    var conv = chat.find_child("Conversazione", true, false).text
    var cronaca = ""
    var storia = get_tree().current_scene.find_child("ThoughtHistory", true, false)
    if storia != null:
        var etichette = storia.find_children("*", "RichTextLabel", true, false)
        if etichette.size() > 0: cronaca = etichette[0].text
    var parti = [
        "chat ancora aperta: " + str(chat.visible),
        "conversazione: " + conv,
        "cronaca contiene la riga: " + str(cronaca.contains("Salve, tutto bene?")),
        "cronaca contiene la risposta di ${nome}: " + str(cronaca.contains("${nome}")),
    ]
    return "\\n".join(parti)`));

  if (!risposta) {
    console.log('(salto la seconda riga: senza provider la risposta non può arrivare)');
  } else {
    console.log('== seconda riga (la chat continua)');
    console.log(await gd(`
      var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
      if chat == null or not chat.visible: return "chat chiusa"
      var input = chat.find_child("Input", true, false)
      if not input.editable: return "input ancora bloccato: la risposta gira ancora"
      input.text = "Guardati alle spalle."
      input.emit_signal("text_changed", input.text)
      chat.find_child("Invia", true, false).emit_signal("pressed")
      return "inviata"`));
    let seconda = false;
    for (let i = 0; i < 10 && !seconda; i++) {
      await dormi(3000);
      const conv = await gd(`
        var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
        return chat.find_child("Conversazione", true, false).text`);
      const scambiMonokuma = String(conv).split('Monokuma:').length - 1;
      if (String(conv).includes('Guardati alle spalle.') && scambiMonokuma >= 2) seconda = true;
    }
    console.log(await gd(`
      var chat = get_tree().current_scene.find_child("ChatWindow", true, false)
      if chat == null: return "NO ChatWindow"
      var conv = chat.find_child("Conversazione", true, false).text
      var scambi_monokuma = conv.split("Monokuma:").size() - 1
      return "chat ancora aperta: " + str(chat.visible) + " | righe di Monokuma: " + str(scambi_monokuma) + " | prima: " + str(conv.contains("Salve, tutto bene?")) + " | seconda: " + str(conv.contains("Guardati alle spalle."))`));
  }

  console.log('== screenshot');
  const shot = await tool('game_screenshot', {}, 30000);
  const img = (shot.content ?? []).find(c => c.type === 'image');
  if (img) {
    writeFileSync(`${DUMP}.png`, Buffer.from(img.data, 'base64'));
    console.log(`salvata in ${DUMP}.png`);
  } else console.log('nessuna immagine:', JSON.stringify(shot).slice(0, 300));

  console.log('== errori di gioco (esclusi i warning dell\'autoload MCP)');
  const err = testo(await tool('game_get_errors', {}, 20000));
  console.log(err.split('\n').filter(r => !r.includes('mcp_interaction_server') && r.trim() !== '').join('\n') || '(nessuno)');
}

main()
  .catch(e => { console.error('ERRORE:', e.message); process.exitCode = 1; })
  .finally(() => {
    // stop_project ripristina project.godot: toglie l'autoload iniettato.
    rpc('tools/call', { name: 'stop_project', arguments: {} }, 20000)
      .then(r => {
        if (r.error) console.error('stop errore:', JSON.stringify(r.error));
        else console.log('stop:', testo(r.result) || 'ok');
      })
      .catch(e => console.error('stop fallito:', e.message))
      .finally(() => server.kill());
  });
