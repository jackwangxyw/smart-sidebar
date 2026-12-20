// Writes shape.json from the mockup's own shape.js. Run: node make-shape.js
const fs = require('fs'), path = require('path'), vm = require('vm');
const src = fs.readFileSync(path.join(__dirname, '../../../mockup/shape.js'), 'utf8');
const { Spring, profile, outline } = vm.runInNewContext(src + ';({ Spring, profile, outline })');

let seed = 7;
const rnd = (a, b) => { seed = (seed * 48271) % 2147483647; return a + (b - a) * seed / 2147483647; };
const r = (a, b, w) => ({ a, b, w });
const cases = {
  'nothing': [],
  'idle bar': [r(655, 785, 6)],
  'too thin to draw': [r(655, 785, 0.3)],
  'too short to draw': [r(655, 656, 20)],
  'strip': [r(442, 998, 68)],
  'strip and bubble': [r(442, 998, 68), r(524, 618, 228)],
  'bubble flush with the top': [r(442, 998, 68), r(442, 536, 244)],
  'bubble flush with the bottom': [r(442, 998, 68), r(904, 998, 330)],
  'bubble past the strip end': [r(442, 998, 68), r(380, 782, 344)],
  'bubble barely wider than the strip': [r(442, 998, 68), r(600, 694, 71)],
  'same width': [r(442, 998, 68), r(600, 694, 68)],
  'touching': [r(100, 200, 50), r(200, 300, 50)],
  'two runs, fillets share the gap': [r(100, 200, 50), r(230, 300, 80)],
  'two runs far apart': [r(100, 200, 50), r(600, 700, 80)],
  'shorter than its curves': [r(700, 720, 68)],
  'inside out': [r(720, 700, 68)],
};
for (let i = 0; i < 60; i++) {
  const a = rnd(200, 700), h = rnd(5, 560), c = rnd(150, 900), k = rnd(5, 400);
  cases['random ' + i] = [r(a, a + h, rnd(0, 80)), r(c, c + k, rnd(0, 380))];
}
const shapes = [];
for (const [name, rects] of Object.entries(cases))
  for (const [corner, notch] of [[36, 36], [36, 34], [50, 50]])
    shapes.push({ name, rects, corner, notch, width: 400, d: outline(profile(rects), corner, corner, notch, u => 400 - u) });

const springs = [[340, 0.784], [500, 0.7], [160, 1], [800, 0.28]].map(([k, z]) => {
  const s = new Spring(10); s.t = 250; s.v = -40;
  const xs = [];
  for (let i = 0; i < 400; i++) { if (i === 120) s.t = 60; s.step(1 / 300, k, z); xs.push(s.x); }
  return { k, z, xs };
});
fs.writeFileSync(path.join(__dirname, 'shape.json'), JSON.stringify({ shapes, springs }));
console.log(shapes.length, 'shapes,', springs.length, 'springs');
