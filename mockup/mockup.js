const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
const clamp = (x, a, b) => Math.min(b, Math.max(a, x));
const el = (html) => { const t = document.createElement('template'); t.innerHTML = html.trim(); return t.content.firstChild; };

// ---------- tuning ----------
const DEFAULTS = { speed: 340, bounce: 0.3, barW: 6, barLen: 130, curve: 36, openDelay: 40, closeDelay: 220 };
const saved = JSON.parse(localStorage.getItem('tune') || '{}');
const tune = Object.fromEntries(Object.keys(DEFAULTS).map(k => [k, saved[k] ?? DEFAULTS[k]]));
const SLIDERS = [
  ['speed', 'Speed', 100, 800, 10, ''], ['bounce', 'Bounce', 0, 1, 0.05, ''],
  ['barW', 'Bar width', 3, 14, 1, ' px'], ['barLen', 'Bar length', 60, 300, 10, ' px'],
  ['curve', 'Curves', 10, 48, 1, ' px'], ['openDelay', 'Open delay', 0, 300, 10, ' ms'], ['closeDelay', 'Close delay', 0, 800, 20, ' ms'],
];
const STRIP = 68, PITCH = 86, PAD = 20, MARGIN = 40, GEAR_ROOM = 82;
const SETTINGS = { w: 340, h: 436 };
const GEAR_U = STRIP / 2; // gear center to the edge, and the radius of the curve around it
const GREEN = '#3ddc84', AMBER = '#ffb020', BLUE = '#4a9eff', RED = '#ff4b4b';
const HIGH = 90; // percent of the 5-hour limit that sets off the orange warning

// ---------- icons ----------
const gearPath = (() => {
  let d = '';
  for (let i = 0; i < 48; i++) {
    const a = i / 48 * 2 * Math.PI, r = 8.2 + 1.5 * Math.tanh(2.2 * Math.cos(a * 6));
    d += `${i ? 'L' : 'M'}${(12 + r * Math.sin(a)).toFixed(2)} ${(12 - r * Math.cos(a)).toFixed(2)}`;
  }
  return d + 'Z';
})();
const I = {
  claude: '<path class="solid" d="m4.7144 15.9555 4.7174-2.6471.079-.2307-.079-.1275h-.2307l-.7893-.0486-2.6956-.0729-2.3375-.0971-2.2646-.1214-.5707-.1215-.5343-.7042.0546-.3522.4797-.3218.686.0608 1.5179.1032 2.2767.1578 1.6514.0972 2.4468.255h.3886l.0546-.1579-.1336-.0971-.1032-.0972L6.973 9.8356l-2.55-1.6879-1.3356-.9714-.7225-.4918-.3643-.4614-.1578-1.0078.6557-.7225.8803.0607.2246.0607.8925.686 1.9064 1.4754 2.4893 1.8336.3643.3035.1457-.1032.0182-.0728-.164-.2733-1.3539-2.4467-1.445-2.4893-.6435-1.032-.17-.6194c-.0607-.255-.1032-.4674-.1032-.7285L6.287.1335 6.6997 0l.9957.1336.419.3642.6192 1.4147 1.0018 2.2282 1.5543 3.0296.4553.8985.2429.8318.091.255h.1579v-.1457l.1275-1.706.2368-2.0947.2307-2.6957.0789-.7589.3764-.9107.7468-.4918.5828.2793.4797.686-.0668.4433-.2853 1.8517-.5586 2.9021-.3643 1.9429h.2125l.2429-.2429.9835-1.3053 1.6514-2.0643.7286-.8196.85-.9046.5464-.4311h1.0321l.759 1.1293-.34 1.1657-1.0625 1.3478-.8804 1.1414-1.2628 1.7-.7893 1.36.0729.1093.1882-.0183 2.8535-.607 1.5421-.2794 1.8396-.3157.8318.3886.091.3946-.3278.8075-1.967.4857-2.3072.4614-3.4364.8136-.0425.0304.0486.0607 1.5482.1457.6618.0364h1.621l3.0175.2247.7892.522.4736.6376-.079.4857-1.2142.6193-1.6393-.3886-3.825-.9107-1.3113-.3279h-.1822v.1093l1.0929 1.0686 2.0035 1.8092 2.5075 2.3314.1275.5768-.3218.4554-.34-.0486-2.2039-1.6575-.85-.7468-1.9246-1.621h-.1275v.17l.4432.6496 2.3436 3.5214.1214 1.0807-.17.3521-.6071.2125-.6679-.1214-1.3721-1.9246L14.38 17.959l-1.1414-1.9428-.1397.079-.674 7.2552-.3156.3703-.7286.2793-.6071-.4614-.3218-.7468.3218-1.4753.3886-1.9246.3157-1.53.2853-1.9004.17-.6314-.0121-.0425-.1397.0182-1.4328 1.9672-2.1796 2.9446-1.7243 1.8456-.4128.164-.7164-.3704.0667-.6618.4008-.5889 2.386-3.0357 1.4389-1.882.929-1.0868-.0062-.1579h-.0546l-6.3385 4.1164-1.1293.1457-.4857-.4554.0608-.7467.2307-.2429 1.9064-1.3114Z"/>',
  codex: '<path class="solid" d="M22.2819 9.8211a5.9847 5.9847 0 0 0-.5157-4.9108 6.0462 6.0462 0 0 0-6.5098-2.9A6.0651 6.0651 0 0 0 4.9807 4.1818a5.9847 5.9847 0 0 0-3.9977 2.9 6.0462 6.0462 0 0 0 .7427 7.0966 5.98 5.98 0 0 0 .511 4.9107 6.051 6.051 0 0 0 6.5146 2.9001A5.9847 5.9847 0 0 0 13.2599 24a6.0557 6.0557 0 0 0 5.7718-4.2058 5.9894 5.9894 0 0 0 3.9977-2.9001 6.0557 6.0557 0 0 0-.7475-7.0729zm-9.022 12.6081a4.4755 4.4755 0 0 1-2.8764-1.0408l.1419-.0804 4.7783-2.7582a.7948.7948 0 0 0 .3927-.6813v-6.7369l2.02 1.1686a.071.071 0 0 1 .038.052v5.5826a4.504 4.504 0 0 1-4.4945 4.4944zm-9.6607-4.1254a4.4708 4.4708 0 0 1-.5346-3.0137l.142.0852 4.783 2.7582a.7712.7712 0 0 0 .7806 0l5.8428-3.3685v2.3324a.0804.0804 0 0 1-.0332.0615L9.74 19.9502a4.4992 4.4992 0 0 1-6.1408-1.6464zM2.3408 7.8956a4.485 4.485 0 0 1 2.3655-1.9728V11.6a.7664.7664 0 0 0 .3879.6765l5.8144 3.3543-2.0201 1.1685a.0757.0757 0 0 1-.071 0l-4.8303-2.7865A4.504 4.504 0 0 1 2.3408 7.872zm16.5963 3.8558L13.1038 8.364 15.1192 7.2a.0757.0757 0 0 1 .071 0l4.8303 2.7913a4.4944 4.4944 0 0 1-.6765 8.1042v-5.6772a.79.79 0 0 0-.407-.667zm2.0107-3.0231l-.142-.0852-4.7735-2.7818a.7759.7759 0 0 0-.7854 0L9.409 9.2297V6.8974a.0662.0662 0 0 1 .0284-.0615l4.8303-2.7866a4.4992 4.4992 0 0 1 6.6802 4.66zM8.3065 12.863l-2.02-1.1638a.0804.0804 0 0 1-.038-.0567V6.0742a4.4992 4.4992 0 0 1 7.3757-3.4537l-.142.0805L8.704 5.459a.7948.7948 0 0 0-.3927.6813zm1.0976-2.3654l2.602-1.4998 2.6069 1.4998v2.9994l-2.5974 1.4997-2.6067-1.4997Z"/>',
  pc: '<rect x="6" y="6" width="12" height="12" rx="2.5"/><path d="M10 2.5V6M14 2.5V6M10 18v3.5M14 18v3.5M2.5 10H6M2.5 14H6M18 10h3.5M18 14h3.5"/>',
  shelf: '<path d="M4 13.5 6.6 5h10.8L20 13.5V19H4zM4 13.5h4.6l1.4 2.4h4l1.4-2.4H20"/>',
  timer: '<circle cx="12" cy="13.5" r="7.5"/><path d="M12 9.5v4l2.6 1.6M9.5 2.5h5"/>',
  music: '<path d="M9 18V5.5l10-2V16"/><circle cx="6.5" cy="18" r="2.5"/><circle cx="16.5" cy="16" r="2.5"/>',
  gear: `<circle cx="12" cy="12" r="3"/><path d="${gearPath}"/>`,
  plus: '<path d="M12 5v14M5 12h14"/>',
  minus: '<path d="M5 12h14"/>',
  x: '<path d="m5 5 14 14M19 5 5 19"/>',
  reset: '<path d="M5 12a7 7 0 1 0 2.2-5.1M5 4v4h4"/>',
};
const icon = n => `<svg class="i" viewBox="0 0 24 24">${I[n]}</svg>`;
const solid = p => `<svg viewBox="0 0 24 24"><path d="${p}"/></svg>`;
const PREV = solid('M6 5h2.5v14H6zM20 5v14L9.5 12z'), NEXT = solid('M15.5 5H18v14h-2.5zM4 5v14l10.5-7z');
const PLAY = solid('M7 4.5v15L20 12z'), PAUSE = solid('M6.5 5h4v14h-4zM13.5 5h4v14h-4z');

// ---------- pretend data ----------
const art = body => `url("data:image/svg+xml,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 200">${body}</svg>`)}")`;
const TRACKS = [
  { t: 'Low Tide Radio', a: 'Marrow Lane', len: 214, c: '#ff8a4c', art: art('<rect width="200" height="200" fill="#f2a65a"/><circle cx="118" cy="92" r="50" fill="#e4432f"/><path d="M0 118h200v82H0z" fill="#20303f"/><path d="M62 132h112M76 146h84M54 160h104M90 174h60" stroke="#f2a65a" stroke-width="5"/>') },
  { t: 'Fog Signal', a: 'Ida Quill', len: 187, c: '#7fb2ff', art: art('<rect width="200" height="200" fill="#dfe7ee"/>' + [150, 122, 94, 66, 38].map((r, i) => `<circle cx="30" cy="180" r="${r}" fill="${['#b3cbe6', '#7fa6d6', '#4a78b8', '#264f8f', '#0f2a57'][i]}"/>`).join('')) },
  { t: 'Copper Wire', a: 'The Understudies', len: 251, c: '#e7c24b', art: art('<rect width="200" height="200" fill="#173a2f"/>' + [0, 1, 2, 3, 4, 5, 6].map(i => `<path d="M${-20 + i * 34} 210C${10 + i * 34} 120 ${-40 + i * 38} 90 ${20 + i * 30} -10" fill="none" stroke="${i % 2 ? '#e7c24b' : '#d9683c'}" stroke-width="9"/>`).join('')) },
];
const SHOT = art('<rect width="200" height="200" fill="#26323d"/><rect x="22" y="34" width="156" height="104" rx="8" fill="#f5f7f9"/><path d="M38 60h90M38 80h120M38 100h70" stroke="#a9b4bf" stroke-width="8"/>');
const file = (name, label, c, img) => ({ name, label, c, img });
let recents = [file('Screenshot 141.png', '', '#26323d', SHOT), file('Unit 5 FRQ.pdf', 'PDF', '#ff7d6b'), file('hinge v4.step', 'STEP', '#8fd0ff'), file('logs.zip', 'ZIP', '#f3cf6b')];
let shelf = [];
const music = { i: 0, pos: 71, playing: true, col: 108, big: localStorage.getItem('big') === '1', scrubUntil: 0 };
const SCRUB = 5; // seconds per wheel notch
const usage = { claude: [62, 41], codex: [21, 12] };
const pc = { cpu: 12, ram: 47, gpu: 34 };
const timer = { set: 12 * 60, left: 12 * 60, span: 12 * 60, running: false }; // span = what a full ring means
let msg = null; // {text, color} waiting on Claude

// ---------- items ----------
const ring = ic => `<div class="ring"><svg class="r" viewBox="0 0 44 44"><circle class="tr" cx="22" cy="22" r="19"/><circle class="val" cx="22" cy="22" r="19" pathLength="100" stroke-dasharray="100" stroke-dashoffset="100"/></svg>${icon(ic)}</div><span class="cap"></span>`;
const head = (title, note = '') => `<div class="abs head"><i></i><b>${title}</b><span>${note}</span></div>`;
const cols = (...c) => `<div class="abs cols">${c.map(([k, label]) => `<div><div class="big ${k}"></div><div class="lab">${label}</div></div>`).join('')}</div>`;
const usagePanel = title => head(title, '2h 14m left') + cols(['n0', '5-hour'], ['n1', 'Weekly']);
const ITEMS = [
  { id: 'music', name: 'Music', accent: TRACKS[0].c, w: () => music.big ? 276 : 111 + music.col, h: () => music.big ? 402 : 94, icon: '<div class="mini"></div>',
    panel: `<div class="abs cover" title="Switch size"><div></div></div><div class="abs song"></div><div class="abs by"></div>
      <div class="abs prog"><div class="line"><i class="meter"></i></div><span class="now"></span><span class="end"></span></div>
      <div class="abs ctl"><button class="prev" aria-label="Previous">${PREV}</button><button class="play" aria-label="Play or pause"></button><button class="next" aria-label="Next">${NEXT}</button></div>
      <div class="abs scrub meter"></div>` },
  { id: 'claude', name: 'Claude usage', accent: '#d97757', w: () => msg ? 262 : 160, h: () => 94, icon: ring('claude'), panel: usagePanel('Claude') + '<button class="abs go-to">Open</button>' },
  { id: 'codex', name: 'Codex usage', accent: '#a67be2', w: () => 160, h: () => 94, icon: ring('codex'), panel: usagePanel('Codex') },
  { id: 'pc', name: 'System', accent: '#4dfab4', w: () => 232, h: () => 94, icon: ring('pc'),
    panel: head('System') + cols(['c', 'CPU'], ['r', 'RAM'], ['g', 'GPU']) },
  { id: 'shelf', name: 'Shelf', accent: '#c3cad6', w: () => 296, h: () => 126, icon: `<div class="ring disc">${icon('shelf')}</div><span class="cap"></span>`, panel: '<div class="abs shelf-h"><span></span><button></button></div><div class="tiles"></div>' },
  { id: 'timer', name: 'Timer', accent: BLUE, w: () => 262, h: () => 94, icon: ring('timer'),
    panel: `${head('Timer')}<div class="abs big clock"></div><div class="abs tb"><button class="minus" aria-label="Less time">${icon('minus')}</button><button class="plus" aria-label="More time">${icon('plus')}</button><button class="rst" aria-label="Reset">${icon('reset')}</button><button class="go" aria-label="Start or pause"></button></div>` },
];
const by = Object.fromEntries(ITEMS.map(x => [x.id, x]));
const content = $('#content');
for (const it of ITEMS) {
  it.on = true; it.running = true;
  it.y = new Spring(innerHeight / 2); it.show = new Spring(0); it.size = new Spring(1);
  it.btn = el(`<button class="icon" aria-label="${it.name}" style="--accent:${it.accent}">${it.icon}</button>`);
  it.box = el(`<div class="panel" style="--accent:${it.accent}">${it.panel}</div>`);
  content.append(it.box, it.btn);
  it.btn.onclick = () => { st.pinned = st.pinned === it.id ? null : it.id; };
}

// ---------- settings ----------
const cfg = { side: 'right', up: 0.5, monitor: 2, downloads: true, shots: true, sound: true, ring: 15, fullscreen: true, startup: true };
const toggle = (key, label, ic, sub) => `<button class="sw${sub ? ' sub' : ''}" role="switch" data-key="${key}">${ic ? icon(ic) : ''}<span>${label}</span><u></u></button>`;
const setBox = el(`<div class="panel" id="settings"><nav><button class="on" data-p="bar">Bar</button><button data-p="items">Items</button><button data-p="timer">Timer</button><button class="x" aria-label="Close settings">${icon('x')}</button></nav>
  <div class="page-s on" data-p="bar">
    <div class="f"><p>Side</p><div class="seg" data-seg="side"><button data-v="left">Left</button><button data-v="right">Right</button></div></div>
    <div class="f"><p>Height</p><div class="seg" data-seg="up"><button data-v="0.25">1/4 up</button><button data-v="0.5">Halfway</button><button data-v="0.75">3/4 up</button></div><input type="range" min="0.08" max="0.92" step="0.01" aria-label="Height" style="margin-top:12px"></div>
    <div class="f"><p>Monitor</p><div class="mons"><button data-v="0">1</button><button data-v="1">2</button><button data-v="2">3</button></div></div>
    ${toggle('fullscreen', 'Hide for fullscreen apps')}${toggle('startup', 'Start with Windows')}
  </div>
  <div class="page-s" data-p="items">${ITEMS.map(i => toggle('item:' + i.id, i.name, i.id) + (i.id === 'shelf' ? toggle('downloads', 'Recent downloads', '', 1) + toggle('shots', 'Recent screenshots', '', 1) : '')).join('')}</div>
  <div class="page-s" data-p="timer">
    <div class="f"><p>When time's up, ring for</p><div class="seg" data-seg="ring"><button data-v="5">5 s</button><button data-v="15">15 s</button><button data-v="60">1 min</button><button data-v="0">Hover</button></div></div>
    ${toggle('sound', 'Sound')}
  </div></div>`);
content.append(setBox);
$('#gear').innerHTML = icon('gear');
$('#gear').onclick = () => { st.settings = !st.settings; st.open = false; };
$('.x', setBox).onclick = () => { st.settings = false; };
$$('nav [data-p]', setBox).forEach(b => b.onclick = () => $$('[data-p]', setBox).forEach(n => n.classList.toggle('on', n.dataset.p === b.dataset.p)));
const getKey = k => k.startsWith('item:') ? by[k.slice(5)].on : cfg[k];
$$('.sw', setBox).forEach(b => b.onclick = () => {
  const k = b.dataset.key;
  if (k.startsWith('item:')) by[k.slice(5)].on = !getKey(k); else cfg[k] = !cfg[k];
  paintSettings(); paintShelf();
});
$$('[data-seg=side] button', setBox).forEach(b => b.onclick = () => { if (b.dataset.v !== cfg.side) { cfg.side = b.dataset.v; st.flipping = true; } paintSettings(); });
$$('[data-seg=up] button', setBox).forEach(b => b.onclick = () => { cfg.up = +b.dataset.v; paintSettings(); });
$$('[data-seg=ring] button', setBox).forEach(b => b.onclick = () => { cfg.ring = +b.dataset.v; paintSettings(); });
$('input', setBox).oninput = e => { cfg.up = +e.target.value; paintSettings(); };
$$('.mons button', setBox).forEach(b => b.onclick = () => { cfg.monitor = +b.dataset.v; paintSettings(); });
function paintSettings() {
  $$('.sw', setBox).forEach(b => b.setAttribute('aria-checked', getKey(b.dataset.key)));
  $$('[data-seg=side] button', setBox).forEach(b => b.classList.toggle('on', b.dataset.v === cfg.side));
  $$('[data-seg=up] button', setBox).forEach(b => b.classList.toggle('on', +b.dataset.v === cfg.up));
  $$('[data-seg=ring] button', setBox).forEach(b => b.classList.toggle('on', +b.dataset.v === cfg.ring));
  $('input', setBox).value = cfg.up;
  $$('.mons button', setBox).forEach(b => b.classList.toggle('on', +b.dataset.v === cfg.monitor));
}

// ---------- painting the panels ----------
function roll(node, text) {
  if (node.dataset.s === text) return;
  const chars = [...text], shape = text.replace(/\d/g, '0');
  if (node.dataset.shape !== shape) {
    node.innerHTML = chars.map(c => /\d/.test(c) ? `<span class="d"><span>${[...'0123456789'].join('\n')}</span></span>` : `<span>${c}</span>`).join('');
    node.dataset.shape = shape;
  }
  chars.forEach((c, i) => { if (/\d/.test(c)) node.children[i].firstChild.style.transform = `translateY(${-c * 1.1}em)`; });
  node.dataset.s = text;
}
const mmss = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
const setRing = (it, pct, cap) => { $('.val', it.btn).style.strokeDashoffset = 100 - pct; $('.cap', it.btn).textContent = cap; };

const ruler = document.createElement('canvas').getContext('2d');
const textWidth = (text, font) => { ruler.font = font; return Math.ceil(ruler.measureText(text).width); };
function paintTrack() {
  const it = by.music, k = TRACKS[music.i];
  music.col = clamp(Math.max(textWidth(k.t, '500 13.5px Inter'), textWidth(k.a, '400 11.5px Inter')), 100, 170); // the small bubble is as wide as its text
  it.box.style.setProperty('--col', music.col + 'px');
  $('.cover div', it.box).style.backgroundImage = $('.mini', it.btn).style.backgroundImage = k.art;
  $('.song', it.box).textContent = k.t; $('.end', it.box).textContent = mmss(k.len);
  it.box.style.setProperty('--accent', k.c);
}
function skip(n) { music.i = (music.i + n + TRACKS.length) % TRACKS.length; music.pos = 0; paintTrack(); }
function paintMusic(now) {
  const b = by.music.box, k = TRACKS[music.i], p = $('.play', b);
  if (p.dataset.s !== String(music.playing)) { p.innerHTML = music.playing ? PAUSE : PLAY; p.dataset.s = music.playing; }
  $('.line .meter', b).style.setProperty('--p', music.pos / k.len * 100); $('.now', b).textContent = mmss(music.pos);
  $('.scrub', b).style.setProperty('--p', music.pos / k.len * 100);
  const scrubbing = now < music.scrubUntil, under = scrubbing && !music.big ? `${mmss(music.pos)} / ${mmss(k.len)}` : k.a;
  if ($('.by', b).textContent !== under) $('.by', b).textContent = under;
  const m = clamp(Math.min(grow.x, (b1.x - b0.x - 94) / 308), 0, 1); // how big the bubble really is right now, so the cover can't outgrow it
  b.style.setProperty('--m', m); b.style.setProperty('--swap', m < .5 ? clamp(1 - m / .12, 0, 1) : clamp((m - .7) / .3, 0, 1));
  b.classList.toggle('big-music', m >= .5); b.classList.toggle('scrubbing', scrubbing);
}
function paintUsage(id) {
  const it = by[id], [a, w] = usage[id];
  roll($('.n0', it.box), a + '%'); roll($('.n1', it.box), w + '%');
  setRing(it, a, a + '%');
}
function setClaude(now, week) { // warns once on the way up
  const was = usage.claude[0]; usage.claude = [now, week]; paintUsage('claude');
  const warn = now >= 100 && was < 100 ? 'out' : now >= HIGH && now < 100 && was < HIGH ? 'high' : null;
  if (warn && !st.open) signal(warn);
  if (now < HIGH && (st.signal === 'high' || st.signal === 'out')) st.signal = null; // the limit reset
}
function paintMsg() {
  const it = by.claude;
  it.box.classList.toggle('has-msg', !!msg);
  $('.head b', it.box).textContent = msg ? msg.text : 'Claude';
  if (msg) it.box.style.setProperty('--hot', msg.color);
}
function paintPc() {
  const b = by.pc.box;
  for (const [k, v] of [['.c', pc.cpu], ['.r', pc.ram], ['.g', pc.gpu]]) roll($(k, b), Math.round(v) + '%');
  setRing(by.pc, pc.cpu, Math.round(pc.cpu) + '%');
}
const timerActive = () => timer.running || timer.left < timer.set;
function paintTimer() {
  const b = by.timer.box, active = timerActive(), go = $('.go', b);
  roll($('.clock', b), mmss(Math.ceil(timer.left)).padStart(5, '0'));
  if (go.dataset.s !== String(timer.running)) { go.innerHTML = timer.running ? PAUSE : PLAY; go.dataset.s = timer.running; }
  b.classList.toggle('active', active);
  $('.head span', b).textContent = timer.running ? 'ends ' + new Date(Date.now() + timer.left * 1000).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }) : active ? 'paused' : '';
  setRing(by.timer, active ? timer.left / timer.span * 100 : 0, active ? mmss(Math.ceil(timer.left)) : 'Timer');
}
function fileEl(f, cls) {
  const n = el('<div class="file"><div></div><span></span></div>');
  if (cls) n.classList.add(cls);
  n.firstChild.style.backgroundColor = f.c; if (f.img) n.firstChild.style.backgroundImage = f.img;
  n.firstChild.textContent = f.label; n.lastChild.textContent = f.name; n.title = f.name;
  return n;
}
const shelfFiles = () => shelf.length ? shelf : recents.filter(f => f.img ? cfg.shots : cfg.downloads);
function paintShelf() {
  const b = by.shelf.box, files = shelfFiles().slice(0, 4), box = $('.tiles', b);
  $('.shelf-h span', b).textContent = shelf.length ? `${shelf.length} on the shelf` : files.length ? 'Recent files' : 'Drop a file here to keep it handy';
  $('.shelf-h button', b).textContent = shelf.length ? 'Clear' : '';
  $('.cap', by.shelf.btn).textContent = shelf.length || 'Shelf';
  const old = new Map($$('.tile', box).map(n => [n.f, n])); box.textContent = '';
  files.forEach((f, i) => { const n = old.get(f) || fileEl(f, 'tile'); n.f = f; n.i = i; n.onpointerdown = e => startDrag(e, f, 'shelf'); box.append(n); });
  fanShelf();
}
function fanShelf() {
  const on = by.shelf.box.classList.contains('on');
  $$('.tile', by.shelf.box).forEach(n => {
    n.style.transitionDelay = on ? n.i * 35 + 60 + 'ms' : '0ms'; n.style.zIndex = 9 - n.i;
    n.style.transform = on ? `translateX(${n.i * 66}px)` : `translateX(${n.i * 5}px) rotate(${(n.i - 1) * 7}deg)`;
  });
}

// ---------- controls inside panels ----------
const mb = by.music.box;
$('.prev', mb).onclick = () => skip(-1); $('.next', mb).onclick = () => skip(1);
$('.play', mb).onclick = () => { music.playing = !music.playing; };
$('.cover', mb).onclick = () => { if (music.big) st.grace = { w: bw.x, a: b0.x, b: b1.x }; music.big = !music.big; localStorage.setItem('big', music.big ? 1 : 0); };
$('.line', mb).onclick = e => { const r = e.currentTarget.getBoundingClientRect(); music.pos = (e.clientX - r.left) / r.width * TRACKS[music.i].len; };
// you're looking at Claude, so it has nothing left to tell you (the timer keeps ringing)
function seenClaude() { msg = null; paintMsg(); if (st.signal !== 'timer') st.signal = null; }
$('.go-to', by.claude.box).onclick = $('#claudeWin').onclick = seenClaude;
$('.shelf-h button', by.shelf.box).onclick = () => { shelf = []; paintShelf(); };
$('.go', by.timer.box).onclick = () => { timer.running = !timer.running; };
$('.rst', by.timer.box).onclick = () => { timer.running = false; timer.left = timer.span = timer.set; };
const setTimer = s => { timer.running = false; timer.set = timer.span = timer.left = clamp(Math.round(s / 60) * 60, 60, 120 * 60); };
// buttons go to the next multiple of 5 minutes, scrolling moves by 1
$('.plus', by.timer.box).onclick = () => setTimer((Math.floor(timer.set / 300) + 1) * 300);
$('.minus', by.timer.box).onclick = () => setTimer((Math.ceil(timer.set / 300) - 1) * 300);

let audio = null;
function chime() {
  if (!cfg.sound) return;
  audio ||= new AudioContext(); audio.resume();
  [659.3, 880, 1108.7].forEach((hz, i) => {
    const at = audio.currentTime + .02 + i * .12, o = audio.createOscillator(), g = audio.createGain();
    o.frequency.value = hz; g.gain.setValueAtTime(0, at); g.gain.linearRampToValueAtTime(.16, at + .01); g.gain.exponentialRampToValueAtTime(.0005, at + .9);
    o.connect(g).connect(audio.destination); o.start(at); o.stop(at + .95);
  });
}

// ---------- dragging files ----------
let drag = null;
function startDrag(e, f, from, node) {
  e.preventDefault();
  const ghost = fileEl(f, 'ghost'); document.body.append(ghost);
  drag = { f, from, node, ghost }; moveGhost(e);
  st.hold = from === 'shelf'; if (node) node.style.opacity = .3;
}
const moveGhost = e => { drag.ghost.style.transform = `translate(${e.clientX - 29}px,${e.clientY - 27}px)`; };
function endDrag() {
  const d = drag; drag = null; d.ghost.remove(); st.hold = false;
  if (d.node) d.node.style.opacity = '';
  if (d.from === 'desk') {
    if (st.pocket) { swallow([d.f]); d.node.remove(); } else if (shelfShowing() && overSidebar()) { keep(d.f); d.node.remove(); } else { d.node.style.left = P.x - 29 + 'px'; d.node.style.top = P.y - 27 + 'px'; }
  } else if (!overSidebar()) { shelf = shelf.filter(f => f !== d.f); paintShelf(); putOnDesk(d.f, P.x - 29, P.y - 27); }
}
const keep = f => { shelf = [f, ...shelf.filter(x => x !== f)]; paintShelf(); };
function putOnDesk(f, x, y) { const n = fileEl(f); n.style.left = x + 'px'; n.style.top = y + 'px'; n.onpointerdown = e => startDrag(e, f, 'desk', n); $('#desk').append(n); }
putOnDesk(file('front panel.step', 'STEP', '#8fd0ff'), 40, 40); putOnDesk(file('BOM.xlsx', 'XLSX', '#7fdc9c'), 40, 140);
// real files dragged in from Explorer (only the name is used)
let osDrag = false;
addEventListener('dragover', e => { e.preventDefault(); osDrag = true; point(e); });
addEventListener('dragleave', e => { if (!e.relatedTarget) { osDrag = false; P.in = false; } });
addEventListener('drop', e => {
  e.preventDefault(); osDrag = false; point(e);
  const files = [...e.dataTransfer.files].map(f => file(f.name, f.name.split('.').pop().slice(0, 4).toUpperCase(), '#d7dce4'));
  if (!files.length) return;
  if (st.pocket) swallow(files); else if (shelfShowing() && overSidebar()) files.forEach(keep);
});

// The drop pocket: a file near the bar pulls a bulge out of it, touching that opens a pocket
// with a slot, and dropping makes the bar swallow the file. The icon strip never opens.
const POCKET = { w: 124, h: 130 };
const pocketBox = el('<div class="panel" id="pocket"><div class="slot"></div><div class="lab"></div></div>');
content.append(pocketBox);
const carrying = () => (drag?.from === 'desk' || osDrag) && by.shelf.on;
const shelfShowing = () => activeId() === 'shelf';
function openPocket() {
  st.pocket = true; st.pocketV = kept() ? (b0.x + b1.x) / 2 : (s0.t + s1.t) / 2;
  if (!kept()) { b0.snap(s0.x); b1.snap(s1.x); bw.x = sw.x; bw.v = sw.v; } // the hump becomes the pocket
  $('.lab', pocketBox).textContent = 'Drop to keep';
}
function swallow(files) {
  const slot = $('.slot', pocketBox).getBoundingClientRect(), tile = fileEl(files[0]), away = side === 'right' ? 1 : -1;
  tile.className = 'land'; $('span', tile).remove(); pocketBox.append(tile); files.forEach(keep);
  const from = `translate(${P.x - slot.x - slot.width / 2}px,${P.y - slot.y - slot.height / 2}px) scale(1.1) rotate(-4deg)`;
  tile.animate([{ transform: from }, { transform: 'none' }], { duration: 300, easing: 'cubic-bezier(.2,1.3,.4,1)' });
  tile.animate([{ transform: 'none', opacity: 1 }, { transform: `translateX(${away * 70}px) scale(.35)`, opacity: 0 }], { duration: 260, delay: 640, easing: 'cubic-bezier(.5,0,.9,.4)', fill: 'forwards' }).onfinish = () => tile.remove();
  $('.lab', pocketBox).textContent = `${shelf.length} on the shelf`;
  st.eat = performance.now(); bw.v += 260;
}
// Runs before the normal hover logic. True means the pocket owns the bar right now.
function senseFile(now) {
  if (st.open || kept() === 'shelf') return false;
  if (st.eat) { if (now - st.eat > 700) { st.eat = 0; st.pocket = false; st.full = true; sw.v += 190; } return true; }
  if (st.full) { if (within(sw.x, s0.x, s1.x, 4) || bw.x > sw.x + 8) return true; st.full = false; } // mouse still there after the drop, don't pop open
  if (!carrying()) { st.pocket = false; return false; }
  if (st.pocket) st.pocket = within(bw.x, b0.x, b1.x, 24);
  else if (within(sw.x, s0.x, s1.x, 10) || kept() && within(bw.x, b0.x, b1.x, 10)) openPocket();
  return true;
}

// ---------- state ----------
const st = { open: false, hover: null, pinned: null, settings: false, flipping: false, hold: false, grace: null, lockV: null, signal: null, sigT: 0, pocket: false, pocketV: 0, eat: 0, full: false, enterT: 0, leaveT: 0, gulp: -1 };
const HOP = 310;
const ball = { x: 0, v: 0, rest: 0, kicks: 0 }; // the ringing timer's hop
const P = { x: 0, y: 0, u: 1e4, v: 0, in: false };
let side = cfg.side;
const [sw, s0, s1, bw, b0, b1, gs, grow] = Array.from({ length: 8 }, () => new Spring(0)); // grow: 0 small music, 1 big
let gearY = 0;
const inset = new Spring(STRIP); // gap between a bubble and the edge, closes up when a pinned bubble is alone
const round = new Spring(tune.curve); // corner radius, grows while the bar humps toward a dragged file
const setFade = new Spring(0); // 1 while the settings panel covers the bar, keeps bar color off it
const toX = u => side === 'right' ? innerWidth - u : u;
const point = e => { P.x = e.clientX; P.y = e.clientY; P.u = side === 'right' ? innerWidth - 1 - e.clientX : e.clientX; P.v = e.clientY; P.in = true; };
addEventListener('pointermove', e => { point(e); if (drag) moveGhost(e); });
addEventListener('pointerup', e => { point(e); if (drag) endDrag(); });
document.documentElement.addEventListener('pointerleave', () => { P.in = false; });
const within = (w, a, b, m) => P.in && P.u <= w + m && P.v >= a - m && P.v <= b + m;
const overSidebar = () => within(sw.x, s0.x, s1.x, 8) || within(bw.x, b0.x, b1.x, 8);
const visible = () => ITEMS.filter(i => i.on && i.running);
const kept = () => st.pinned && by[st.pinned].on && by[st.pinned].running ? st.pinned : null; // a pinned item that isn't there right now counts as none
const activeId = () => { if (st.pocket) return null; const id = st.open ? st.hover || st.pinned : st.pinned; return id && by[id].on && by[id].running ? id : null; };

const showsTimer = () => timer.running && !st.signal && (st.open || kept() !== 'timer');
const showsPill = () => !st.pocket && (!!st.signal || showsTimer()); // the bar is widened with a pill inside
function signal(kind) { st.signal = kind; st.sigT = performance.now(); if (kind === 'timer') Object.assign(ball, { x: 0, v: HOP, rest: 0, kicks: 0 }); }
function timeUp() {
  timer.running = false; timer.left = timer.span = timer.set; chime();
  if (!st.open) signal('timer');
  else $('.ring', by.timer.btn).animate([{ transform: 'scale(1)' }, { transform: 'scale(1.22)' }, { transform: 'scale(1)' }], { duration: 420, iterations: 4, easing: 'ease-in-out' });
}

function sense(now) {
  if (st.signal === 'timer' && cfg.ring && now - st.sigT > cfg.ring * 1000 && ball.x < .5) st.signal = null; // rang long enough
  if (st.settings || st.flipping) { st.enterT = st.leaveT = 0; return; }
  if (senseFile(now)) { st.enterT = 0; return; }
  if (!st.open) {
    const atBar = P.in && P.u <= sw.x + 1 && (P.v >= s0.x && P.v <= s1.x || kept() && P.v >= b0.x && P.v <= b1.x);
    if (!atBar || st.hold) { st.enterT = 0; return; }
    st.enterT ||= now;
    if (now - st.enterT < tune.openDelay) return;
    st.open = true; st.enterT = st.leaveT = 0; st.hover = null; st.lockV = null;
    if (st.signal) { st.hover = st.signal === 'timer' ? 'timer' : 'claude'; st.lockV = P.v; st.signal = null; }
  }
  const inStrip = within(sw.x, s0.x, s1.x, 6), inBubble = activeId() && within(bw.x, b0.x, b1.x, 6);
  const inGear = P.in && P.u <= STRIP + 4 && P.v > s1.x - 10 && P.v < gearY + 30;
  // the bubble shrank away from under the mouse: where it used to be still counts until the mouse leaves or catches up
  if (st.grace && (inStrip || inBubble && !music.big && grow.x < .05 || !within(st.grace.w, st.grace.a, st.grace.b, 6))) st.grace = null;
  if (inStrip || inBubble || inGear || st.hold || st.grace) st.leaveT = 0;
  else {
    st.leaveT ||= now;
    if (now - st.leaveT > tune.closeDelay) { st.open = false; st.hover = null; st.leaveT = 0; return; }
  }
  if (drag?.from === 'desk' || osDrag) { if (by.shelf.on) st.hover = 'shelf'; return; }
  if (st.hold || !inStrip || P.u > STRIP) return;
  if (st.lockV !== null) { if (Math.abs(P.v - st.lockV) < 24) return; st.lockV = null; }
  const near = visible().reduce((m, i) => !m || Math.abs(i.y.x - P.v) < Math.abs(m.y.x - P.v) ? i : m, null);
  if (near) st.hover = near.id;
}

// Where everything wants to be.
function place() {
  const H = innerHeight, list = visible(), len = list.length * PITCH + PAD * 2, want = H * (1 - cfg.up);
  const pill = showsPill(), barLen = tune.barLen + (pill ? 44 : 0);
  const barC = clamp(want, barLen / 2 + tune.curve, H - barLen / 2 - tune.curve);
  const c = clamp(want, len / 2 + MARGIN, Math.max(len / 2 + MARGIN, H - len / 2 - GEAR_ROOM)), top = c - len / 2;
  list.forEach((it, i) => { it.y.t = top + PAD + PITCH * (i + .5); if (it.show.x < .02) it.y.snap(it.y.t); });
  const id = activeId(), hide = st.flipping, idle = tune.barW + (pill ? 10 : 0);
  inset.t = !st.open && kept() ? (pill ? idle : 0) : STRIP;
  grow.t = music.big ? 1 : 0;
  if (st.settings && !hide) {
    const a = clamp(c - SETTINGS.h / 2, MARGIN, Math.max(MARGIN, H - SETTINGS.h - GEAR_ROOM)), b = a + SETTINGS.h;
    sw.t = idle; s0.t = b0.t = a; s1.t = b1.t = b; bw.t = SETTINGS.w;
  } else if (st.pocket && !hide) {
    const a = clamp(st.pocketV - POCKET.h / 2, MARGIN, H - POCKET.h - MARGIN);
    sw.t = idle; s0.t = b0.t = a; s1.t = b1.t = a + POCKET.h; bw.t = POCKET.w;
  } else {
    sw.t = hide ? 0 : st.open ? STRIP : idle;
    s0.t = st.open ? top : barC - barLen / 2; s1.t = st.open ? top + len : barC + barLen / 2;
    if (id && !hide) {
      const it = by[id], h = it.h();
      let a = it.y.t - h / 2;
      if (h < len) a = clamp(a, top, top + len - h);
      if (Math.abs(a - top) < tune.curve) a = top; // flush with the strip ends, like the video
      if (Math.abs(a + h - top - len) < tune.curve) a = top + len - h;
      a = clamp(a, MARGIN, Math.max(MARGIN, H - h - GEAR_ROOM));
      if (bw.x < STRIP + 2) { b0.snap(it.y.t - 30); b1.snap(it.y.t + 30); }
      bw.t = inset.t + it.w(); b0.t = a; b1.t = a + h;
      if (!st.open) { s0.t = a; s1.t = a + h; } // pinned and alone: the bar tucks in behind the bubble
    } else {
      bw.t = sw.t;
      if (!st.open && bw.x > sw.x + 8) { s0.t = Math.min(s0.t, b0.x); s1.t = Math.max(s1.t, b1.x); } // stay joined until the bubble is in
      else if (!st.open) { b0.t = s0.t; b1.t = s1.t; }
    }
  }
  // A file on its way in: the whole bar gathers into one round hump that leans out and follows it.
  const e0 = barC - barLen / 2, e1 = barC + barLen / 2, far = Math.hypot(P.u, Math.max(0, e0 - P.v, P.v - e1));
  const lure = carrying() && P.in && !st.open && !st.pocket && !st.eat && !st.full && !kept() && !st.settings ? clamp(1 - far / 360, 0, 1) : 0;
  if (lure) {
    const at = clamp(P.v, e0, e1), gather = Math.min(1, lure * 2);
    s0.t += (at - 58 - s0.t) * gather; s1.t += (at + 58 - s1.t) * gather; sw.t += 46 * lure ** 1.4;
    b0.t = s0.t; b1.t = s1.t; bw.t = sw.t;
  }
  round.t = tune.curve + (64 - tune.curve) * Math.min(1, lure * 2);
  gs.t = (st.open || st.settings) && !hide ? 1 : 0;
  for (const it of ITEMS) {
    it.show.t = !st.settings && !hide && it.on && it.running && st.open ? 1 : 0;
    it.size.t = st.open && P.in && P.u < STRIP ? 1 + .16 * Math.exp(-(((P.v - it.y.x) / 34) ** 2)) : 1;
  }
}

function physics(dt) {
  const k = tune.speed, z = 1 - tune.bounce * .72;
  for (const s of [sw, s0, s1, bw, grow, inset, round]) s.step(dt, k, z);
  gs.step(dt, k * .8, z);
  setFade.t = st.settings ? 1 : 0; setFade.step(dt, setFade.t ? 900 : 160, 1);
  // the leading edge of a moving bubble runs ahead, so it stretches on the way
  const dir = Math.sign((b0.t + b1.t) - (b0.x + b1.x)), zb = Math.min(1, z + .12);
  b0.step(dt, k * (dir < 0 ? 1.5 : .85), zb); b1.step(dt, k * (dir > 0 ? 1.5 : .85), zb);
  for (const it of ITEMS) { it.y.step(dt, k, z); it.show.step(dt, k * 1.4, 1); it.size.step(dt, 500, .7); }
  if (st.signal !== 'timer') ball.x = 0;
  else if (ball.rest > 0) { ball.rest -= dt; if (ball.rest <= 0) { ball.v = HOP; if (++ball.kicks % 2 === 0) chime(); } }
  else {
    ball.v -= 2300 * dt; ball.x += ball.v * dt;
    if (ball.x < 0) { // lands on the edge: squashes longer, hops again lower
      s0.v += ball.v * .9; s1.v -= ball.v * .9;
      ball.x = 0; ball.v *= -.55; if (ball.v < 70) { ball.v = 0; ball.rest = .7; }
    }
  }
  if (st.gulp >= 0) { st.gulp += dt / .62; if (st.gulp >= 1) { st.gulp = -1; sw.v += 190; } }
}

const bodyP = $('#body'), clipP = $('#clipPath'), track = $('#track'), drain = $('#drain'), gear = $('#gear');
function draw(now) {
  const alone = kept() && !st.open && !st.settings, push = alone ? ball.x * .4 : 0; // the timer bounce shoves a pinned bubble instead
  const hop = alone || st.open ? 0 : ball.x, pinch = hop * .6; // the whole bar hops, and gets shorter while it's out
  const tuck = st.pocket ? clamp((bw.x - 20) / 50, 0, 1) : 0; // the bar's own ends disappear into the pocket as it opens
  const rects = [{ a: s0.x + pinch + (b0.x - s0.x) * tuck, b: s1.x - pinch + (b1.x - s1.x) * tuck, w: sw.x + hop }];
  if (bw.x > sw.x + .5) rects.push({ a: b0.x, b: b1.x, w: bw.x + push });
  if (st.gulp >= 0 && !st.open) { const at = s0.x + 24 + (s1.x - s0.x - 48) * st.gulp; rects.push({ a: at - 22, b: at + 22, w: sw.x + 12 * Math.sin(Math.PI * st.gulp) }); }
  const d = outline(profile(rects), round.x, round.x, round.x + (GEAR_U - round.x) * clamp(gs.x, 0, 1), toX);
  bodyP.setAttribute('d', d); clipP.setAttribute('d', d); content.style.clipPath = d ? `path('${d}')` : 'inset(50%)';

  // color on the idle bar
  const closed = (1 - clamp((sw.x - 20) / 22, 0, 1)) * clamp(1 - setFade.x * 1.6, 0, 1), t = (now - st.sigT) / 1000;
  // the pill inside the widened bar: timer drains to the bottom, done keeps filling from the top and running out at the bottom, the rest flash
  const pad = (alone ? 16 : 26) + pinch, p0 = s0.x + pad, p1 = Math.max(p0 + 5, s1.x - pad), all = p1 - p0;
  const thick = 5 + hop * .1, px = toX(Math.min(sw.x, tune.barW + 10) / 2 + hop * .75 + push * .5) - thick / 2;
  const seen = showsPill() ? closed * clamp((sw.x - tune.barW - 3) / 6, 0, 1) : 0;
  let fill = all, top = p0, lit = 1;
  if (st.signal === 'done') {
    const lap = Math.max(0, t - .12) % 2.4, end = clamp((lap - 1) / 1.4, 0, 1), from = all * end * end * (3 - 2 * end);
    fill = all * (1 - (1 - clamp(lap / 1.2, 0, 1)) ** 3) - from; top = Math.min(p0 + from, p1 - Math.max(thick, fill)); lit = clamp(fill / thick, 0, 1);
  }
  else if (st.signal === 'ask') lit = .25 + .75 * (.5 - .5 * Math.cos(t * 4.4));
  else if (st.signal === 'high' || st.signal === 'out') lit = .15 + .85 * (.5 - .5 * Math.cos(t * 2.1)); // slow, 3 s a flash
  else if (!st.signal) { fill = all * timer.left / timer.span; top = p1 - Math.max(thick, fill); }
  for (const [r, y, h, o] of [[track, p0, all, 1], [drain, top, Math.max(thick, fill), lit]]) {
    for (const [k, v] of [['x', px], ['y', y], ['width', thick], ['height', h], ['rx', thick / 2]]) r.setAttribute(k, v);
    r.style.opacity = seen * o;
  }
  drain.setAttribute('fill', { done: GREEN, ask: AMBER, high: by.claude.accent, out: RED }[st.signal] || BLUE);

  // contents hang off the bubble's outer edge, so its round corners never cut across them
  const ride = w => `translate(${(side === 'right' ? -1 : 1) * (bw.x + push - w)}px,${b0.x}px)`;
  const id = activeId();
  for (const it of ITEMS) {
    const o = clamp(it.show.x, 0, 1), was = it.box.classList.contains('on');
    it.btn.style.opacity = o; it.btn.style.transform = `translateY(${it.y.x}px) scale(${(.6 + .4 * o) * it.size.x})`; it.btn.classList.toggle('live', it.show.t === 1);
    const on = id === it.id && !st.settings && !st.flipping && bw.x - inset.x > it.w() * .8;
    it.box.classList.toggle('on', on); it.box.style.transform = ride(it.w()); it.box.style.width = it.w() + 'px'; it.box.style.height = it.h() + 'px';
    const over = inset.x - (bw.x + push - it.w()); // how far it has slid under the strip icons: gone before it gets there
    it.box.style.transition = over > 1 ? 'none' : ''; it.box.style.opacity = over > 1 ? (on ? clamp(1 - over / 45, 0, 1) : 0) : '';
    if (it.id === 'shelf' && on !== was) fanShelf();
  }
  by.shelf.box.classList.toggle('dropping', drag?.from === 'desk' || osDrag);
  pocketBox.classList.toggle('on', st.pocket && bw.x > POCKET.w * .6); pocketBox.style.transform = ride(POCKET.w);
  setBox.classList.toggle('on', st.settings && !st.flipping && bw.x > SETTINGS.w * .7); setBox.style.transform = ride(SETTINGS.w);
  gearY = (bw.x > sw.x + .5 ? Math.max(s1.x, b1.x) : s1.x) + GEAR_U;
  gear.style.transform = `translate(${toX(GEAR_U)}px,${gearY}px) scale(${Math.max(0, gs.x)})`; gear.style.visibility = gs.x < .02 ? 'hidden' : '';
}

let last = performance.now(), slow = 1;
function frame(now) {
  const real = clamp((now - last) / 1000, 0, .05); last = now;
  sense(now); place();
  for (let left = real * slow; left > 1e-5; left -= 1 / 240) physics(Math.min(left, 1 / 240));
  if (st.flipping && Math.max(sw.x, bw.x) < 1.5) { side = cfg.side; document.body.classList.toggle('left', side === 'left'); st.flipping = false; P.in = false; }
  if (music.playing) { music.pos += real; if (music.pos >= TRACKS[music.i].len) skip(1); }
  if (timer.running) { timer.left -= real; if (timer.left <= 0) timeUp(); }
  paintMusic(now); paintTimer(); draw(now);
  requestAnimationFrame(frame);
}
document.fonts.ready.then(paintTrack); // measure again with the real font
addEventListener('wheel', e => {
  const id = activeId(); if (!id || !overSidebar()) return;
  if (id === 'music') { music.pos = clamp(music.pos - e.deltaY / 100 * SCRUB, 0, TRACKS[music.i].len - 1); music.scrubUntil = performance.now() + 900; }
  if (id === 'timer' && !timerActive()) setTimer(timer.left - Math.sign(e.deltaY) * 60);
}, { passive: true });
setInterval(() => {
  pc.gpu = clamp(pc.gpu + (Math.random() - .48) * 16, 8, 96); pc.cpu = clamp(pc.cpu + (Math.random() - .5) * 9, 3, 70);
  pc.ram = clamp(pc.ram + (Math.random() - .5) * 1.5, 30, 80);
  paintPc();
}, 1000);

// ---------- bench ----------
const doIt = {
  done() { msg = { text: 'Finished in Isotone', color: GREEN }; paintMsg(); if (!st.open) signal('done'); },
  ask() { msg = { text: 'Wants to run a command', color: AMBER }; paintMsg(); if (!st.open) signal('ask'); },
  download() { recents = [file(`part ${recents.length + 1}.step`, 'STEP', ['#b9f0a8', '#ffb3d1', '#8fd0ff'][recents.length % 3]), ...recents]; paintShelf(); if (!st.open) st.gulp = 0; },
  timer() { timer.left = timer.span = 3; timer.running = true; },
  track() { skip(1); },
  high() { setClaude(62, 41); setClaude(94, 47); },
  out() { setClaude(62, 41); setClaude(100, 48); },
  reset() { setClaude(0, 48); },
};
$$('[data-do]').forEach(b => b.onclick = () => doIt[b.dataset.do]());
$$('[data-run]').forEach(c => c.onchange = () => { by[c.dataset.run].running = c.checked; });
const save = () => localStorage.setItem('tune', JSON.stringify(tune));
function paintSliders() {
  $('#sliders').innerHTML = SLIDERS.map(([k, n, a, b, s, u]) => `<label>${n}<input type="range" min="${a}" max="${b}" step="${s}" value="${tune[k]}" data-k="${k}"><output>${tune[k]}${u}</output></label>`).join('');
  $$('#sliders input').forEach((n, i) => n.oninput = () => { tune[n.dataset.k] = +n.value; n.nextSibling.textContent = n.value + SLIDERS[i][5]; save(); });
}
$('#slow').onchange = e => { slow = e.target.checked ? .25 : 1; };
$('#reset').onclick = () => { Object.assign(tune, DEFAULTS); save(); paintSliders(); };
$('#copy').onclick = async e => { const b = e.currentTarget; await navigator.clipboard.writeText(JSON.stringify(tune)); b.textContent = 'Copied'; setTimeout(() => { b.textContent = 'Copy values'; }, 1200); };
const setBg = v => { document.body.dataset.bg = v; $$('#bgs [data-bg]').forEach(b => b.classList.toggle('on', b.dataset.bg === v)); };
$$('#bgs [data-bg]').forEach(b => b.onclick = () => setBg(b.dataset.bg));
$('#full').onclick = () => document.fullscreenElement ? document.exitFullscreen() : document.documentElement.requestFullscreen();
addEventListener('keydown', e => { if (e.key.toLowerCase() === 'h' && !e.ctrlKey) $('#bench').classList.toggle('off'); if (e.key === 'Escape') st.settings = false; });

setBg('dusk'); paintSliders(); paintSettings(); paintTrack(); paintMsg(); paintUsage('claude'); paintUsage('codex'); paintPc(); paintShelf();
place(); for (const s of [sw, s0, s1, bw, b0, b1]) s.snap(s.t);
requestAnimationFrame(frame);
