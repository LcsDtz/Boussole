'use strict';
// Le module Stream Deck de Boussole. Il parle au logiciel Stream Deck par WebSocket, et à Boussole par un canal local
// (voir SceneLink.cs). Rien ne sort de l'ordinateur, et il n'y a aucune dépendance.
const net = require('node:net');
const os = require('node:os');

const COUNT = 5;
const PIPE = process.env.BOUSSOLE_PIPE || `\\\\.\\pipe\\Boussole.Scenes.${os.userInfo().username}`;
const RETRY = 2000;

const argument = (name) => process.argv[process.argv.indexOf(name) + 1];

/** Les touches visibles : contexte → { scene, multi }. */
const keys = new Map();
/** Ce que dit Boussole, ou rien si elle n'est pas lancée. */
let state = null;
let link = null;
/** La touche dont les réglages sont ouverts dans le logiciel Stream Deck. */
let inspected = null;

// ----- Stream Deck -----

const deck = new WebSocket(`ws://127.0.0.1:${argument('-port')}`);
const send = (message) => {
  if (deck.readyState === WebSocket.OPEN) deck.send(JSON.stringify(message));
};

deck.addEventListener('open', () => {
  send({ event: argument('-registerEvent'), uuid: argument('-pluginUUID') });
  connect();
});
deck.addEventListener('close', () => process.exit(0));
deck.addEventListener('error', () => process.exit(1));
deck.addEventListener('message', ({ data }) => {
  const { event, context, payload } = JSON.parse(data);
  switch (event) {
    case 'willAppear':
      keys.set(context, { scene: sceneOf(context, payload), multi: payload.isInMultiAction === true });
      draw(context);
      break;
    case 'didReceiveSettings':
      keys.set(context, { scene: sceneOf(context, payload), multi: payload.isInMultiAction === true });
      draw(context);
      break;
    case 'willDisappear':
      keys.delete(context);
      break;
    case 'keyDown':
      press(context, sceneOf(context, payload));
      break;
    case 'propertyInspectorDidAppear':
    case 'sendToPlugin': // les réglages, une fois prêts, redemandent les noms
      inspected = context;
      inform();
      break;
    case 'propertyInspectorDidDisappear':
      if (inspected === context) inspected = null;
      break;
  }
});

const isScene = (value) => Number.isInteger(value) && value >= 0 && value < COUNT;

/** La scène d'une touche. Une touche neuve prend la première scène qu'aucune autre n'a : on en pose cinq, c'est réglé. */
function sceneOf(context, payload) {
  const chosen = Number(payload.settings?.scene ?? NaN);
  if (isScene(chosen)) return chosen;
  if (keys.has(context)) return keys.get(context).scene;
  const taken = new Set([...keys.values()].map((key) => key.scene));
  const free = [...Array(COUNT).keys()].find((index) => !taken.has(index)) ?? 0;
  send({ event: 'setSettings', context, payload: { ...payload.settings, scene: free } });
  return free;
}

function press(context, scene) {
  if (link && state?.scenes?.[scene]) link.write(JSON.stringify({ load: scene }) + '\n');
  else send({ event: 'showAlert', context });
}

function inform() {
  if (inspected) send({
    event: 'sendToPropertyInspector',
    context: inspected,
    payload: { running: state !== null, names: [...Array(COUNT).keys()].map((index) => state?.scenes?.[index]?.name ?? null) },
  });
}

// ----- Boussole -----

function connect() {
  let text = '';
  const socket = net.connect(PIPE);
  socket.setEncoding('utf8');
  socket.on('connect', () => { link = socket; });
  socket.on('data', (part) => {
    text += part;
    const lines = text.split('\n');
    text = lines.pop();
    for (const line of lines) {
      try {
        state = JSON.parse(line);
      } catch {
        continue;
      }
      drawAll();
    }
  });
  socket.on('error', () => {}); // « close » suit toujours
  socket.on('close', () => {
    const was = state;
    link = null;
    state = null;
    if (was) drawAll();
    setTimeout(connect, RETRY);
  });
}

// ----- Les touches -----

function drawAll() {
  for (const context of keys.keys()) draw(context);
  inform();
}

function draw(context) {
  const { scene, multi } = keys.get(context);
  if (multi) return; // dans une action multiple, il n'y a pas de touche à dessiner
  const known = state?.scenes?.[scene];
  const title = state === null ? 'Lance\nBoussole' : known ? wrap(known.name) : `Scène ${scene + 1}\nvide`;
  const image = picture(known?.zones ?? [], state !== null && state.active === scene, state !== null && !!known);
  send({ event: 'setImage', context, payload: { image: `data:image/svg+xml;base64,${Buffer.from(image).toString('base64')}` } });
  send({ event: 'setTitle', context, payload: { title } });
}

/** Deux lignes au plus, coupées entre les mots : une touche est étroite. */
function wrap(name) {
  const width = 10;
  const lines = [''];
  for (const word of name.trim().split(/\s+/)) {
    const line = lines[lines.length - 1];
    if (!line) lines[lines.length - 1] = word;
    else if (line.length + 1 + word.length <= width) lines[lines.length - 1] = `${line} ${word}`;
    else lines.push(word);
  }
  const shown = lines.slice(0, 2).map((line) => (line.length > width ? `${line.slice(0, width - 1)}…` : line));
  if (lines.length > 2 && !shown[1].endsWith('…')) shown[1] = `${shown[1].slice(0, width - 1)}…`;
  return shown.join('\n');
}

const PLACES = { Up: [0, -1], Left: [-1, 0], Center: [0, 0], Right: [1, 0], Down: [0, 1] };

/** La croix de Boussole : les écrans que la scène utilise sont pleins, et la scène en place est allumée. */
function picture(zones, active, usable) {
  const size = 24;
  const step = 28;
  const cells = Object.entries(PLACES).map(([zone, [x, y]]) => {
    const used = zones.includes(zone);
    const fill = !used ? 'none' : active ? (zone === 'Center' ? '#FFFFFF' : '#FFE1EC') : zone === 'Center' ? '#F590B4' : '#A97FF0';
    const line = active ? '#FFFFFF' : usable ? '#7C5BB5' : '#54486A';
    return `<rect x="${72 + x * step - size / 2}" y="${48 + y * step - size / 2}" width="${size}" height="${size}" rx="5" fill="${fill}" stroke="${line}" stroke-width="2"/>`;
  }).join('');
  const back = active
    ? '<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#8B55E0"/><stop offset="1" stop-color="#E0578B"/></linearGradient></defs><rect width="144" height="144" fill="url(#g)"/>'
    : `<rect width="144" height="144" fill="${usable ? '#221833' : '#17121F'}"/>`;
  return `<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144">${back}${cells}</svg>`;
}