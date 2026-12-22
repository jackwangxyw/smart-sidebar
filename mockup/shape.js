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
// An end that sticks out less than the curve melts into the round corner it would have without it,
// or that corner would pop.
// The very last fillet is a true quarter circle of radius `notch`, because the gear nests in it.
function outline(runs, corner, fillet, notch, toX) {
  let d = '';
  const at = ([u, v]) => `${toX(u).toFixed(2)} ${v.toFixed(2)}`;
  runs.forEach((run, n) => {
    const before = n ? runs[n - 1][runs[n - 1].length - 1].b : -Infinity, after = n + 1 < runs.length ? runs[n + 1][0].a : Infinity;
    // 4 points for each corner: where its curve starts, the two it bends towards, where it ends
    const corners = (run, top, bottom) => {
      const m = run.length, first = run[0], last = run[m - 1];
      if (bottom && m > 1 && last.w < run[m - 2].w && last.b - last.a < corner) {
        const without = corners(run.slice(0, -1), top, true);
        return mix([...without.slice(0, -4), ...thirds(without.slice(-4))], corners(run, top, false), (last.b - last.a) / corner);
      }
      if (top && m > 1 && first.w < run[1].w && first.b - first.a < corner) {
        const without = corners(run.slice(1), true, bottom);
        return mix([...thirds(without.slice(0, 4)), ...without.slice(4)], corners(run, false, bottom), (first.b - first.a) / corner);
      }
      return rounded(run, corner, fillet, n + 1 < runs.length ? fillet : notch, notch, before, after);
    };
    const c = corners(run, true, true);
    d += `M${at(c[0])}`;
    for (let i = 0; i < c.length; i += 4) {
      if (Math.abs(c[i][0] - c[i + 3][0]) + Math.abs(c[i][1] - c[i + 3][1]) < 0.001) continue;
      d += `L${at(c[i])}C${at(c[i + 1])} ${at(c[i + 2])} ${at(c[i + 3])}`;
    }
    d += 'Z';
  });
  return d;
}

const between = (p, q, s) => [p[0] + (q[0] - p[0]) * s, p[1] + (q[1] - p[1]) * s];
const mix = (a, b, part) => a.map((p, i) => between(p, b[i], part * part * (3 - 2 * part)));

// The same curve in three pieces.
function thirds(c) {
  const [first, rest] = cut(c, 1 / 3), [second, third] = cut(rest, 0.5);
  return [...first, ...second, ...third];
}
function cut(c, t) {
  const a = between(c[0], c[1], t), b = between(c[1], c[2], t), d = between(c[2], c[3], t);
  const e = between(a, b, t), f = between(b, d, t), middle = between(e, f, t);
  return [[c[0], a, e, middle], [middle, f, d, c[3]]];
}

function rounded(run, corner, fillet, tail, notch, before, after) {
  const SOFT = 0.6, CIRCLE = 0.5523; // higher than a circle is closer to a squircle
  const top = run[0].a, bottom = run[run.length - 1].b;
  const p = [[0, top - Math.min(fillet, (top - before) / 2)], [0, top]];
  run.forEach(s => p.push([s.w, s.a], [s.w, s.b]));
  p.push([0, bottom], [0, bottom + Math.min(tail, (after - bottom) / 2)]);

  const size = p.map((q, i) => i === 1 ? fillet : i === p.length - 2 ? tail : corner);
  const vArm = i => { // how far corner i reaches along its vertical side
    const j = Math.abs(p[i - 1][0] - p[i][0]) < 1e-6 ? i - 1 : i + 1, l = Math.abs(p[j][1] - p[i][1]);
    return j === 0 || j === p.length - 1 ? l : Math.min(size[i], l / 2);
  };
  const lean = i => { // for the step between corners i and i + 1
    const r = Math.min(vArm(i), vArm(i + 1)), half = Math.abs(p[i + 1][0] - p[i][0]) / 2;
    return half < r ? (1 - SOFT) * (r - half) : 0;
  };
  const c = [];
  for (let i = 1; i < p.length - 1; i++) {
    const [pu, pv] = p[i - 1], [u, v] = p[i], [qu, qv] = p[i + 1];
    const la = Math.abs(u - pu) + Math.abs(v - pv), lb = Math.abs(qu - u) + Math.abs(qv - v);
    const first = i === 1, last = i === p.length - 2;
    const ra = first ? la : Math.min(size[i], la / 2);
    const rb = last ? lb : Math.min(size[i], lb / 2);
    const au = Math.sign(pu - u), av = Math.sign(pv - v), bu = Math.sign(qu - u), bv = Math.sign(qv - v);
    const h = 1 - (last && tail === notch ? CIRCLE : SOFT), ta = au ? bv * lean(i - 1) : 0, tb = bu ? av * lean(i) : 0;
    c.push([u + au * ra, v + av * ra], [u + au * ra * h, v + av * ra * h + ta], [u + bu * rb * h, v + bv * rb * h + tb], [u + bu * rb, v + bv * rb]);
  }
  return c;
}
