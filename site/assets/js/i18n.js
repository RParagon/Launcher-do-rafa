/* Launcher do Rafa · site: as línguas do launcher (português, inglês, espanhol, russo e persa).

   O HTML é escrito em português. Nas outras línguas, troca o texto de cada bloco (um elemento com texto que só tem
   elementos de linha dentro: <strong>, <a>, <span>…) pelo do dicionário /i18n/<língua>.json, que tem o HTML de
   dentro em português como chave. O que o site.js monta passa pelo I18N.t("texto em português", ...valores).
   Sem tradução para um texto, fica o português.

   A língua: ?lang=en no endereço, senão a que a pessoa escolheu antes (localStorage), senão a do navegador
   (português, espanhol, russo e persa pelas iniciais; qualquer outra, inglês).

   tools/site-i18n/extrair.js usa I18N.collect() para listar os textos a traduzir. */
(() => {
  "use strict";

  const LANGS = {
    pt: { name: "Português", short: "PT", locale: "pt-BR" },
    en: { name: "English", short: "EN", locale: "en-US" },
    es: { name: "Español", short: "ES", locale: "es-ES" },
    ru: { name: "Русский", short: "RU", locale: "ru-RU" },
    fa: { name: "فارسی", short: "FA", locale: "fa-IR", rtl: true },
  };
  const KEY = "ldr.lang";

  function pick() {
    try {
      const q = new URLSearchParams(location.search).get("lang");
      if (q && LANGS[q]) { localStorage.setItem(KEY, q); return q; }
      const saved = localStorage.getItem(KEY);
      if (saved && LANGS[saved]) return saved;
    } catch {}
    for (const l of navigator.languages || [navigator.language || ""]) {
      const two = String(l).slice(0, 2).toLowerCase();
      if (LANGS[two]) return two;
    }
    return "en";
  }

  // elementos de linha: um bloco pode ter estes dentro e continua sendo um texto só
  const INLINE = new Set(["A", "ABBR", "B", "BR", "CODE", "EM", "I", "IMG", "KBD", "S", "SMALL", "SPAN", "STRONG", "SUB", "SUP", "TIME", "U"]);
  const SKIP = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEMPLATE", "svg", "SVG", "CODE", "PRE"]);
  const ATTRS = ["alt", "aria-label", "title", "placeholder"];
  const norm = (s) => s.replace(/\s+/g, " ").trim();
  const hasText = (el) => /[A-Za-zÀ-ÿ]/.test(el.textContent);
  // um <svg> (ícone) conta como uma peça só, seja o que tiver dentro
  const allInline = (el) => [...el.children].every((c) => c.tagName.toLowerCase() === "svg" || (INLINE.has(c.tagName) && allInline(c)));

  /** Os blocos de texto debaixo de root (sem os de dentro de outro bloco). */
  function blocks(root) {
    const out = [];
    const walk = (el) => {
      for (const c of el.children) {
        if (SKIP.has(c.tagName) || c.hasAttribute("data-i18n-skip")) continue;
        if (hasText(c) && allInline(c) && !INLINE.has(c.tagName)) out.push(c);
        else if (hasText(c) && allInline(c) && INLINE.has(c.tagName) && !INLINE.has(el.tagName)) {
          // um <a> ou <span> solto num bloco que tem outras coisas (um botão com ícone e texto, por exemplo)
          out.push(c);
        } else walk(c);
      }
    };
    walk(root);
    return out;
  }

  const lang = pick();
  const info = LANGS[lang];
  let dict = {};

  function t(pt, ...args) {
    let s = (lang !== "pt" && dict[pt]) || pt;
    if (args.length) s = s.replace(/\{(\d+)\}/g, (m, i) => (args[i] !== undefined ? args[i] : m));
    return s;
  }

  function apply(root = document.body) {
    if (lang === "pt") return;
    for (const el of blocks(root)) {
      const key = norm(el.innerHTML);
      if (dict[key]) el.innerHTML = dict[key];
    }
    root.querySelectorAll("[" + ATTRS.join("],[") + "]").forEach((el) => {
      for (const a of ATTRS) { const v = el.getAttribute(a); if (v && dict[norm(v)]) el.setAttribute(a, dict[norm(v)]); }
    });
    root.querySelectorAll("option").forEach((o) => { const k = norm(o.textContent); if (dict[k]) o.textContent = dict[k]; });
  }

  /** Para o extrair.js: todos os textos da página, em português. */
  function collect() {
    const seen = new Set();
    const add = (s) => { s = norm(s || ""); if (s && /[A-Za-zÀ-ÿ]/.test(s)) seen.add(s); };
    add(document.title);
    add(document.querySelector('meta[name="description"]')?.content);
    blocks(document.body).forEach((el) => add(el.innerHTML));
    document.querySelectorAll("[" + ATTRS.join("],[") + "]").forEach((el) => ATTRS.forEach((a) => add(el.getAttribute(a))));
    document.querySelectorAll("option").forEach((o) => add(o.textContent));
    return [...seen];
  }

  const ready = (async () => {
    document.documentElement.lang = info.locale;
    document.documentElement.dir = info.rtl ? "rtl" : "ltr";
    if (lang === "pt") return;
    try {
      const r = await fetch(`/i18n/${lang}.json`, { cache: "no-cache" });
      if (r.ok) dict = await r.json();
    } catch {}
    const title = dict[norm(document.title)];
    if (title) document.title = title;
    const meta = document.querySelector('meta[name="description"]');
    if (meta && dict[norm(meta.content)]) meta.content = dict[norm(meta.content)];
    if (document.readyState === "loading") await new Promise((r) => document.addEventListener("DOMContentLoaded", r, { once: true }));
    apply();
  })();

  function set(l) {
    if (!LANGS[l]) return;
    try { localStorage.setItem(KEY, l); } catch {}
    const u = new URL(location.href);
    u.searchParams.delete("lang");
    if (l === lang) return;
    location.replace(u.pathname + u.search + u.hash);
  }

  window.I18N = { lang, locale: info.locale, langs: LANGS, t, apply, ready, set, collect, blocks };
})();
