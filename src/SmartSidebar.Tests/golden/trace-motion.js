// Replays scripted mouse paths through the mockup's own sense/place/physics and returns every frame.
// 144 fps on purpose: the 40 and 220 ms delays never land exactly on a frame, so rounding cannot decide the result.
// make-motion.js runs this inside mockup/index.html and saves the result as motion.json.
() => {
  window.requestAnimationFrame = () => 0;
  const FPS = 144, fresh = JSON.stringify(st);
  // points are [ms, distance from edge, y]; null distance = mouse not near the sidebar at all
  const paths = {
    'brush past the bar': { up: .5, H: 1440, pts: [[0, 400, 720], [300, 0, 720], [320, 0, 720], [330, 300, 720], [900, 300, 720]] },
    'open, visit every icon, leave': { up: .5, H: 1440, pts: [[0, 400, 720], [200, 3, 720], [700, 34, 480], [900, 34, 480], [2600, 34, 960], [2900, 34, 960], [3100, 180, 950], [3600, 180, 950], [3700, 700, 950], [5200, 700, 950]] },
    'leave and come back before it closes': { up: .5, H: 1440, pts: [[0, 2, 700], [600, 34, 700], [700, 500, 700], [850, 500, 700], [900, 34, 640], [1500, 34, 640]] },
    'reach for the gear': { up: .5, H: 1440, pts: [[0, 2, 770], [100, 2, 770], [600, 34, 960], [800, 34, 1030], [1500, 34, 1030], [1600, 34, 1200], [2600, 34, 1200]] },
    'jump between far icons': { up: .5, H: 1440, pts: [[0, 2, 720], [500, 34, 480], [501, 34, 950], [900, 34, 950], [901, 34, 570], [1000, 34, 830], [1800, 34, 830]] },
    'quarter up, tall screen': { up: .25, H: 1600, pts: [[0, 2, 1200], [400, 34, 1100], [1400, 34, 1400], [1800, 500, 1400], [3000, 500, 1400]] },
    'nearly at the top': { up: .92, H: 1440, pts: [[0, 2, 115], [500, 34, 90], [1500, 34, 560], [1600, null, 0], [3000, null, 0]] },
    'short screen': { up: .5, H: 700, pts: [[0, 2, 350], [500, 34, 120], [1500, 34, 620], [1600, null, 0], [3000, null, 0]] },
  };
  // hide = when the mockup starts a side switch: it slides out, and comes back once it's gone
  paths['slide out and back'] = { up: .5, H: 1440, hide: 100, pts: [[0, 400, 720], [2000, 400, 720]] };
  paths['slide out and back under the mouse'] = { up: .5, H: 1440, hide: 205, pts: [[0, 400, 720], [200, 400, 720], [260, 2, 720], [2500, 2, 720]] };
  // acts are [ms, what, argument]
  const strip = 34, off = [1, 900, 720], at = (t, i) => [t, strip, 505 + 86 * i];
  const acted = {
    'pin, leave, come back, unpin': { pts: [[0, 2, 720], [100, 2, 720], at(300, 3), at(900, 3), [1000, 900, 763], [3000, 900, 763], [3100, 2, 763], [3500, 2, 763], at(3600, 3), at(4200, 3), [4300, 900, 763], [6000, 900, 763]], acts: [[700, 'pin', 3], [4000, 'pin', 3]] },
    'pin one, look at others': { pts: [[0, 2, 720], [100, 2, 720], at(300, 0), at(900, 0), at(1500, 5), at(2200, 5), [2300, 900, 720], [4500, 900, 720]], acts: [[700, 'pin', 0]] },
    'pinned item stops running': { pts: [[0, 2, 720], [100, 2, 720], at(300, 2), at(900, 2), [1000, 900, 720], [4000, 900, 720]], acts: [[700, 'pin', 2], [2500, 'run', 2], [3200, 'run', 2]] },
    'item turned off while open': { pts: [[0, 2, 720], [100, 2, 720], at(300, 2), at(2500, 2), [2600, 900, 720], [4000, 900, 720]], acts: [[1200, 'run', 2]] },
    'big music and back, mouse left outside the small bubble': { pts: [[0, 2, 720], [100, 2, 720], at(300, 0), at(800, 0), [900, 200, 600], [2600, 200, 800], [3800, 200, 800], [3900, 900, 800], [5000, 900, 800]], acts: [[700, 'big'], [2700, 'big']] },
    'settings open and close': { pts: [[0, 2, 720], [100, 2, 720], at(300, 4), at(900, 4), [1000, 34, 1032], [1500, 34, 1032], [1700, 200, 700], [3600, 200, 700], [3700, 900, 700], [5200, 900, 700]], acts: [[1400, 'settings'], [3400, 'settings']] },
    'settings, side switched': { pts: [[0, 900, 720], [4500, 900, 720]], acts: [[100, 'settings'], [1500, 'flip'], [3200, 'settings']] },
    'Claude done, then hovered': { pts: [[0, 900, 720], [2500, 900, 720], [2600, 2, 720], [2900, 2, 720], [3000, 60, 700], [4000, 60, 600], [4100, 900, 600], [5500, 900, 600]], acts: [[200, 'signal', 'done']] },
    'Claude asks, then seen': { pts: [[0, 900, 720], [3500, 900, 720]], acts: [[200, 'signal', 'ask'], [2200, 'seen']] },
    'limit warning while pinned': { pts: [[0, 2, 720], [100, 2, 720], at(300, 3), at(900, 3), [1000, 900, 720], [5500, 900, 720]], acts: [[700, 'pin', 3], [2200, 'signal', 'high'], [4200, 'seen']] },
    'timer runs, ends, rings, hovered': { pts: [[0, 900, 720], [7000, 900, 720], [7100, 2, 720], [7600, 2, 720], [7700, 900, 720], [9000, 900, 720]], acts: [[200, 'timer', 1], [2200, 'timer', 0], [2200, 'signal', 'timer']] },
    'timer pinned and ringing': { pts: [[0, 2, 720], [100, 2, 720], at(300, 5), at(900, 5), [1000, 900, 720], [6000, 900, 720]], acts: [[700, 'pin', 5], [1500, 'timer', 1], [2500, 'timer', 0], [2500, 'signal', 'timer']] },
    'file dragged in and dropped': { pts: [[0, 700, 500], [200, 700, 500], [900, 120, 690], [1300, 40, 730], [1500, 8, 720], [2600, 40, 720], [3600, 40, 720], [3700, 700, 720], [5500, 700, 720]], acts: [[200, 'carry', 1], [2300, 'drop']] },
    'file dragged past': { pts: [[0, 500, 300], [200, 500, 300], [1200, 60, 700], [2000, 200, 900], [2600, 700, 900], [4000, 700, 900]], acts: [[200, 'carry', 1], [3000, 'carry', 0]] },
    'file onto a pinned bubble, taken away again': { pts: [[0, 2, 720], [100, 2, 720], at(300, 1), at(900, 1), [1000, 900, 720], [2000, 900, 600], [2500, 100, 590], [3200, 60, 590], [3600, 700, 590], [5500, 700, 590]], acts: [[700, 'pin', 1], [2000, 'carry', 1], [4000, 'carry', 0]] },
    'file onto the pinned shelf': { pts: [[0, 2, 720], [100, 2, 720], at(300, 4), at(900, 4), [1000, 900, 720], [2000, 900, 800], [2500, 100, 840], [3400, 60, 840], [3600, 700, 840], [5500, 700, 840]], acts: [[700, 'pin', 4], [2000, 'carry', 1], [4000, 'carry', 0]] },
    'download lands': { pts: [[0, 900, 720], [2000, 900, 720]], acts: [[300, 'gulp']] },
    'download lands while the timer runs': { pts: [[0, 900, 720], [3000, 900, 720]], acts: [[100, 'timer', 1], [1200, 'gulp']] },
  };
  for (const [n, v] of Object.entries(acted)) paths[n] = { up: .5, H: 1440, ...v };
  const act = {
    pin: i => ITEMS[i].btn.onclick(), run: i => { ITEMS[i].running = !ITEMS[i].running; }, big: () => $('.cover', by.music.box).onclick(),
    settings: () => $('#gear').onclick(), flip: () => { cfg.side = cfg.side === 'left' ? 'right' : 'left'; st.flipping = true; },
    signal: k => { signal(k); st.sigT = last + 1000 / FPS; }, seen: () => seenClaude(), timer: on => { timer.set = timer.span = timer.left = 600; timer.running = !!on; },
    carry: on => { osDrag = !!on; }, drop: () => { osDrag = false; swallow([file('a.step', 'STEP', '#fff')]); st.eat = last + 1000 / FPS; }, gulp: () => { if (!st.open) st.gulp = 0; },
  };
  let body = []; const drawn = profile; profile = r => { body = r.map(q => [q.a, q.b, q.w]); return drawn(r); };
  chime = () => {};
  let seed = 11; const rnd = (a, b) => { seed = (seed * 48271) % 2147483647; return a + (b - a) * seed / 2147483647; };
  for (let n = 0; n < 4; n++) {
    const pts = [[0, 2, 720], [100, 2, 720]]; for (let t = 200; t < 5000; t += rnd(20, 400)) pts.push([t, rnd(0, 100) < 25 ? rnd(68, 420) : rnd(0, 68), rnd(420, 1060)]);
    paths['random ' + n] = { up: .5, H: 1440, pts };
  }
  const realH = Object.getOwnPropertyDescriptor(window, 'innerHeight'), out = [];
  for (const [name, { up, H, pts, hide, acts = [] }] of Object.entries(paths)) {
    Object.defineProperty(window, 'innerHeight', { value: H, configurable: true });
    cfg.up = up; cfg.side = side = 'right'; cfg.ring = 1.99; // never ends exactly on a frame
     Object.assign(ball, { x: 0, v: 0, rest: 0, kicks: 0 }); osDrag = false; msg = null; timer.running = false; timer.left = timer.span = timer.set; for (const it of ITEMS) it.running = true;
    music.big = false; music.col = 108; Object.assign(st, JSON.parse(fresh)); P.in = false; P.u = 1e4;
    for (const s of [gs, grow, setFade]) s.snap(0); inset.snap(STRIP); round.snap(tune.curve);
    for (const it of ITEMS) { it.show.snap(0); it.size.snap(1); it.y.snap(H / 2); }
    sw.snap(0); bw.snap(0); // or a bubble left over from the last path steers place()
    place(); for (const s of [sw, s0, s1, bw, b0, b1]) s.snap(s.t);
    draw(last);
    const frames = [], mouse = [], end = pts.at(-1)[0], hideAt = hide ? Math.ceil(hide * FPS / 1000) : 0, todo = acts.map(([t, what, arg]) => [Math.ceil(t * FPS / 1000), what, arg ?? 0]);
    for (let i = 1; i * 1000 / FPS <= end; i++) {
      const t = i * 1000 / FPS, j = Math.max(1, pts.findIndex(p => p[0] >= t)), [t0, u0, v0] = pts[j - 1], [t1, u1, v1] = pts[j], f = (t - t0) / (t1 - t0);
      P.in = u0 !== null && u1 !== null; P.u = P.in ? u0 + (u1 - u0) * f : 1e4; P.v = P.in ? v0 + (v1 - v0) * f : 0;
      mouse.push([P.in ? 1 : 0, P.u, P.v]);
      if (i === hideAt) st.flipping = true;
      for (const [n, what, arg] of todo) if (n === i) act[what](arg);
      frame(last + 1000 / FPS);
      const num = (n, k) => +n.getAttribute(k), thick = num(track, 'width'), id = activeId();
      const u = side === 'right' ? innerWidth - num(track, 'x') - thick / 2 : num(track, 'x') + thick / 2;
      frames.push([sw.x, s0.x, s1.x, bw.x, b0.x, b1.x, gs.x, by.music.y.x, by.timer.y.x, by.pc.show.x, by.pc.size.x, +st.open, id ? ITEMS.findIndex(x => x.id === id) : -1,
        inset.x, grow.x, round.x, ball.x, setFade.x, gearY, +st.pocket, +st.settings, +(side === 'left'),
        +track.style.opacity, +drain.style.opacity, u, thick, num(track, 'y'), num(track, 'height'), num(drain, 'y'), num(drain, 'height'),
        body.length, ...body.flat(), ...Array(9 - body.flat().length).fill(0)].map(x => +x.toFixed(4)));
    }
    out.push({ name, up, height: H, fps: FPS, hideAt, acts: todo.map(([i, what, arg]) => ({ i, what, arg: String(arg) })), sizes: ITEMS.map(x => [x.w(), x.h()]), mouse, frames });
  }
  profile = drawn;
  if (realH) Object.defineProperty(window, 'innerHeight', realH);
  return out;
}
