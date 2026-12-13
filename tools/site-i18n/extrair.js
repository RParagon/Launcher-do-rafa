// Lista os textos do site para traduzir: node tools/site-i18n/extrair.js  (precisa do Playwright)
// Abre site/index.html servido daqui, sem o site.js (o texto fica como está no HTML), e junta:
//   I18N.collect() (blocos de texto, alt/aria-label/title/placeholder, <option>), os t("...") do site.js,
//   os data-alt das telas e os textos de site/data/ports.json e mods.json.
// Saída: tools/site-i18n/strings.json. Depois, cada site/i18n/<lingua>.json é { "texto em português": "tradução" }.
const fs = require("fs");
const path = require("path");
const http = require("http");
const { chromium } = require("playwright");

const SITE = path.join(__dirname, "..", "..", "site");
const TYPES = { ".html": "text/html", ".js": "text/javascript", ".css": "text/css", ".json": "application/json", ".svg": "image/svg+xml", ".webp": "image/webp", ".png": "image/png", ".jpg": "image/jpeg", ".woff2": "font/woff2" };

(async () => {
  const srv = http.createServer((req, res) => {
    const p = path.join(SITE, decodeURIComponent(new URL(req.url, "http://x").pathname).replace(/\/$/, "/index.html"));
    if (!p.startsWith(SITE) || !fs.existsSync(p)) { res.writeHead(404); return res.end(); }
    res.writeHead(200, { "Content-Type": TYPES[path.extname(p)] || "application/octet-stream" });
    fs.createReadStream(p).pipe(res);
  }).listen(0);
  const port = srv.address().port;
  const browser = await chromium.launch();
  const page = await browser.newPage();
  await page.route("**/*", (r) => {
    const u = r.request().url();
    if (!u.startsWith(`http://127.0.0.1:${port}/`) || u.includes("/assets/js/site.js") || u.includes("/i18n/")) return r.abort();
    return r.continue();
  });
  await page.goto(`http://127.0.0.1:${port}/?lang=pt`, { waitUntil: "domcontentloaded" });
  await page.waitForFunction(() => window.I18N);
  const fromDom = await page.evaluate(() => I18N.ready.then(() => I18N.collect()));
  const alts = await page.evaluate(() => [...document.querySelectorAll("[data-alt]")].map((e) => e.dataset.alt));
  await browser.close();
  srv.close();

  const js = fs.readFileSync(path.join(SITE, "assets", "js", "site.js"), "utf8");
  const fromJs = [...js.matchAll(/\bt\(("(?:[^"\\]|\\.)*")/g)].map((m) => JSON.parse(m[1]));
  const data = [];
  for (const p of JSON.parse(fs.readFileSync(path.join(SITE, "data", "ports.json"), "utf8"))) data.push(p.desc, ...(p.tags || []));
  for (const m of JSON.parse(fs.readFileSync(path.join(SITE, "data", "mods.json"), "utf8"))) data.push(m.desc, m.kind, m.where);

  const norm = (s) => String(s || "").replace(/\s+/g, " ").trim();
  const out = [...new Set([...fromDom, ...alts, ...fromJs, ...data].map(norm).filter((s) => /[A-Za-zÀ-ÿ]/.test(s)))];
  fs.writeFileSync(path.join(__dirname, "strings.json"), JSON.stringify(out, null, 1) + "\n");
  console.log(`${out.length} textos (${fromDom.length} da página, ${fromJs.length} do site.js, ${data.length} dos dados)`);
})();
