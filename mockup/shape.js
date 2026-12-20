// Geometry and springs only, no DOM. This is the part that gets ported to C#.
// u = distance from the screen edge, v = distance down the screen.

class Spring {
  constructor(x) { this.x = x; this.t = x; this.v = 0; }
  snap(x) { this.x = x; this.t = x; this.v = 0; }
  // k = stiffness, z = damping ratio (1 = no overshoot)
  step(dt, k, z) {
    const a = k * (this.t - this.x) - 2 * z * Math.sqrt(k) * this.v;
    this.v += a * dt;
    this.x += this.v * dt;
  }
}

// Union of rects that all sit against the edge, as separate runs of {a, b, w}.
function profile(rects) {
  const live = rects.filter(r => r.w > 0.3 && r.b - r.a > 1);
  const cuts = [...new Set(live.flatMap(r => [r.a, r.b]))].sort((p, q) => p - q);
  const runs = [];
  let run = null;
  for (let i = 0; i + 1 < cuts.length; i++) {
    const a = cuts[i], b = cuts[i + 1], mid = (a + b) / 2;
    if (b - a < 0.01) continue;
    const w = Math.max(0, ...live.filter(r => r.a <= mid && r.b >= mid).map(r => r.w));
    if (w === 0) { run = null; continue; }
    if (!run) { runs.push(run = [{ a, b, w }]); continue; }
    const last = run[run.length - 1];
    if (Math.abs(last.w - w) < 0.01) last.b = b; else run.push({ a, b, w });
  }
  return runs;
}

// One closed outline per run. Every corner is rounded per axis and limited to half
// the side it sits on. A step much shallower than the curve would still leave a ledge where
// its two corners meet, so there the joint leans over and the pair becomes one long S.
// The very last fillet is a true quarter circle of radius `notch`, because the gear nests in it.
function outline(runs, corner, fillet, notch, toX) {
  const SOFT = 0.6, CIRCLE = 0.5523; // higher than a circle is closer to a squircle
  let d = '';
  runs.forEach((run, n) => {
    const top = run[0].a, bottom = run[run.length - 1].b;
    const above = n ? (top - runs[n - 1][runs[n - 1].length - 1].b) / 2 : Infinity;
    const below = n + 1 < runs.length ? (runs[n + 1][0].a - bottom) / 2 : Infinity;
    const tail = n + 1 < runs.length ? fillet : notch;
    const f0 = Math.min(fillet, above), f1 = Math.min(tail, below);
    const p = [[0, top - f0], [0, top]];
    run.forEach(s => p.push([s.w, s.a], [s.w, s.b]));
    p.push([0, bottom], [0, bottom + f1]);

    const at = (u, v) => `${toX(u).toFixed(2)} ${v.toFixed(2)}`;
    const size = p.map((q, i) => i === 1 ? fillet : i === p.length - 2 ? tail : corner);
    const vArm = i => { // how far corner i reaches along its vertical side
      const j = Math.abs(p[i - 1][0] - p[i][0]) < 1e-6 ? i - 1 : i + 1, l = Math.abs(p[j][1] - p[i][1]);
      return j === 0 || j === p.length - 1 ? l : Math.min(size[i], l / 2);
    };
    const lean = i => { // for the step between corners i and i + 1
      const r = Math.min(vArm(i), vArm(i + 1)), half = Math.abs(p[i + 1][0] - p[i][0]) / 2;
      return half < r ? (1 - SOFT) * (r - half) : 0;
    };
    d += `M${at(...p[0])}`;
    for (let i = 1; i < p.length - 1; i++) {
      const [pu, pv] = p[i - 1], [u, v] = p[i], [qu, qv] = p[i + 1];
      const la = Math.abs(u - pu) + Math.abs(v - pv), lb = Math.abs(qu - u) + Math.abs(qv - v);
      if (la < 0.001 && lb < 0.001) continue;
      const first = i === 1, last = i === p.length - 2;
      const ra = first ? la : Math.min(size[i], la / 2);
      const rb = last ? lb : Math.min(size[i], lb / 2);
      const au = Math.sign(pu - u), av = Math.sign(pv - v), bu = Math.sign(qu - u), bv = Math.sign(qv - v);
      const h = 1 - (last && tail === notch ? CIRCLE : SOFT), ta = au ? bv * lean(i - 1) : 0, tb = bu ? av * lean(i) : 0;
      d += `L${at(u + au * ra, v + av * ra)}`
         + `C${at(u + au * ra * h, v + av * ra * h + ta)} ${at(u + bu * rb * h, v + bv * rb * h + tb)} ${at(u + bu * rb, v + bv * rb)}`;
    }
    d += 'Z';
  });
  return d;
}
