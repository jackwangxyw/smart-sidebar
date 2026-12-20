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
  let seed = 11; const rnd = (a, b) => { seed = (seed * 48271) % 2147483647; return a + (b - a) * seed / 2147483647; };
  for (let n = 0; n < 4; n++) {
    const pts = [[0, 2, 720], [100, 2, 720]]; for (let t = 200; t < 5000; t += rnd(20, 400)) pts.push([t, rnd(0, 100) < 25 ? rnd(68, 420) : rnd(0, 68), rnd(420, 1060)]);
    paths['random ' + n] = { up: .5, H: 1440, pts };
  }
  const realH = Object.getOwnPropertyDescriptor(window, 'innerHeight'), out = [];
  for (const [name, { up, H, pts, hide }] of Object.entries(paths)) {
    Object.defineProperty(window, 'innerHeight', { value: H, configurable: true });
    cfg.up = up; music.big = false; music.col = 108; Object.assign(st, JSON.parse(fresh)); P.in = false; P.u = 1e4;
    for (const s of [gs, grow, setFade]) s.snap(0); inset.snap(STRIP); round.snap(tune.curve);
    for (const it of ITEMS) { it.show.snap(0); it.size.snap(1); it.y.snap(H / 2); }
    sw.snap(0); bw.snap(0); // or a bubble left over from the last path steers place()
    place(); for (const s of [sw, s0, s1, bw, b0, b1]) s.snap(s.t);
    draw(last);
    const frames = [], mouse = [], end = pts.at(-1)[0], hideAt = hide ? Math.ceil(hide * FPS / 1000) : 0;
    for (let i = 1; i * 1000 / FPS <= end; i++) {
      const t = i * 1000 / FPS, j = Math.max(1, pts.findIndex(p => p[0] >= t)), [t0, u0, v0] = pts[j - 1], [t1, u1, v1] = pts[j], f = (t - t0) / (t1 - t0);
      P.in = u0 !== null && u1 !== null; P.u = P.in ? u0 + (u1 - u0) * f : 1e4; P.v = P.in ? v0 + (v1 - v0) * f : 0;
      mouse.push([P.in ? 1 : 0, P.u, P.v]);
      if (i === hideAt) st.flipping = true;
      frame(last + 1000 / FPS);
      frames.push([sw.x, s0.x, s1.x, bw.x, b0.x, b1.x, gs.x, by.music.y.x, by.timer.y.x, by.pc.show.x, by.pc.size.x, +st.open, st.hover ? ITEMS.findIndex(x => x.id === st.hover) : -1].map(x => +x.toFixed(5)));
    }
    out.push({ name, up, height: H, fps: FPS, hideAt, sizes: ITEMS.map(x => [x.w(), x.h()]), mouse, frames });
  }
  if (realH) Object.defineProperty(window, 'innerHeight', realH);
  return out;
}
