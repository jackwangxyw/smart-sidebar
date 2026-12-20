// Records motion.json from the mockup in a headless Chrome. Run: node make-motion.js
const fs = require('fs'), os = require('os'), path = require('path'), http = require('http'), { spawn } = require('child_process');
const mockup = path.join(__dirname, '../../../mockup'), chrome = 'C:/Program Files/Google/Chrome/Application/chrome.exe';
const trace = fs.readFileSync(path.join(__dirname, 'trace-motion.js'), 'utf8').replace(/^\/\/.*\n/gm, '').trim();
const runner = `<script>addEventListener('load', async () => { const r = (${trace})(); await fetch('/done', { method: 'POST', body: JSON.stringify(r) }); });</script>`;
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'smart-sidebar-chrome-'));
let browser;
const server = http.createServer((q, a) => {
  if (q.url === '/done') {
    const parts = [];
    q.on('data', d => parts.push(d)).on('end', () => {
      const body = Buffer.concat(parts).toString(); a.end();
      fs.writeFileSync(path.join(__dirname, 'motion.json'), body);
      for (const t of JSON.parse(body)) console.log(`${t.name}: ${t.frames.length} frames, opened ${t.frames.some(f => f[11])}`);
      browser.on('exit', () => { server.close(); fs.rmSync(profile, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 }); });
      browser.kill();
    });
    return;
  }
  const file = path.join(mockup, path.normalize(decodeURIComponent(q.url)));
  if (!fs.existsSync(file)) { a.statusCode = 404; return a.end(); }
  let data = fs.readFileSync(file);
  if (file.endsWith('.html')) data = data.toString().replace('</body>', runner + '</body>');
  a.setHeader('Content-Type', { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.woff2': 'font/woff2' }[path.extname(file)] || 'application/octet-stream');
  a.end(data);
}).listen(0, '127.0.0.1', () => {
  browser = spawn(chrome, ['--headless=new', '--disable-gpu', '--no-first-run', `--user-data-dir=${profile}`, `http://127.0.0.1:${server.address().port}/index.html`], { stdio: 'ignore' });
});
