/* Launcher do Rafa · site
   Tudo que é número vem ao vivo: o servidor do launcher (o mesmo que o launcher usa, com CORS aberto) e a API do GitHub.
   Sem resposta, fica o texto que já está no HTML. */
// espera a língua (i18n.js): o texto da página já trocado antes de o site mexer nele
(window.I18N ? window.I18N.ready : Promise.resolve()).then(() => {
  "use strict";

  const I18N = window.I18N || { lang: "pt", locale: "pt-BR", t: (s, ...a) => s.replace(/\{(\d+)\}/g, (m, i) => a[i] ?? m), set() {}, langs: {} };
  const t = I18N.t;
  const SERVER = "https://automate-online.hr91bv.easypanel.host";
  const REPO = "RParagon/Launcher-do-rafa";
  const RAW_NEWS = `https://raw.githubusercontent.com/${REPO}/main/NOVIDADES.md`;
  const DL = `https://github.com/${REPO}/releases/latest/download/`;

  const $ = (s, el = document) => el.querySelector(s);
  const $$ = (s, el = document) => [...el.querySelectorAll(s)];
  const nf = new Intl.NumberFormat(I18N.locale);
  const brl = (v) => "R$ " + nf.format(Math.round(v));
  const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const icon = (id, cls = "i") => `<svg class="${cls}" aria-hidden="true"><use href="#${id}"/></svg>`;

  async function getJSON(url, opts = {}, ms = 9000) {
    const ctl = new AbortController();
    const t = setTimeout(() => ctl.abort(), ms);
    try {
      const r = await fetch(url, { ...opts, signal: ctl.signal });
      const data = await r.json().catch(() => ({}));
      if (!r.ok) throw Object.assign(new Error(data.erro || r.statusText), { data, status: r.status });
      return data;
    } finally { clearTimeout(t); }
  }
  // POST sem "preflight" do CORS: o servidor lê o JSON pelo corpo, seja qual for o Content-Type
  const postJSON = (path, body) => getJSON(SERVER + path, { method: "POST", headers: { "Content-Type": "text/plain;charset=UTF-8" }, body: JSON.stringify(body) }, 20000);

  // contagem de visitas para o painel: sem cookie e sem nada pessoal, só um número aleatório guardado no navegador
  // (para contar pessoas, não visitas). Quem liga o "Do Not Track" ou é robô não conta.
  const stats = (() => {
    const off = navigator.webdriver || navigator.doNotTrack === "1" || window.doNotTrack === "1" || location.protocol === "file:";
    const send = body => {
      if (off) return;
      const data = JSON.stringify(body);
      try { if (navigator.sendBeacon && navigator.sendBeacon(SERVER + "/site/evento", new Blob([data], { type: "text/plain;charset=UTF-8" }))) return; } catch {}
      fetch(SERVER + "/site/evento", { method: "POST", body: data, keepalive: true, headers: { "Content-Type": "text/plain;charset=UTF-8" } }).catch(() => {});
    };
    let v = "";
    try {
      v = localStorage.getItem("ldr.v") || "";
      if (!/^[0-9a-f]{32}$/.test(v)) {
        v = [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, "0")).join("");
        localStorage.setItem("ldr.v", v);
      }
    } catch { v = [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, "0")).join(""); }
    const ua = navigator.userAgent;
    const os = /Android/i.test(ua) ? "android" : /iPhone|iPad|iPod/i.test(ua) ? "ios" : /Windows/i.test(ua) ? "windows" : /Mac OS X|Macintosh/i.test(ua) ? "mac" : /Linux|X11|CrOS/i.test(ua) ? "linux" : "outro";
    const nav = /SamsungBrowser/i.test(ua) ? "samsung" : /YaBrowser/i.test(ua) ? "yandex" : /OPR\/|Opera/i.test(ua) ? "opera" : /Edg\//i.test(ua) ? "edge"
      : /Firefox|FxiOS/i.test(ua) ? "firefox" : /Chrome|CriOS|Chromium/i.test(ua) ? "chrome" : /Safari/i.test(ua) ? "safari" : "outro";
    let ref = "";
    try { const r = new URL(document.referrer); if (r.hostname !== location.hostname) ref = r.hostname; } catch {}
    const q = new URLSearchParams(location.search);
    const utm = (q.get("utm_source") || q.get("ref") || "").toLowerCase().replace(/[^a-z0-9._-]/g, "").slice(0, 48);
    const mob = /Mobi|Android|iPhone|iPad/i.test(ua) || matchMedia("(pointer: coarse)").matches;
    send({ t: "visita", v, ref, utm, lang: I18N.lang, nav, os, mob });
    const seen = new Set();
    if ("IntersectionObserver" in window) {
      const io = new IntersectionObserver(es => es.forEach(e => {
        if (!e.isIntersecting || seen.has(e.target.id)) return;
        seen.add(e.target.id); io.unobserve(e.target);
        send({ t: "secao", v, s: e.target.id.toLowerCase() });
      }), { threshold: 0.35 });
      document.querySelectorAll("section[id]").forEach(s => io.observe(s));
    }
    const click = c => send({ t: "clique", v, c });
    // os cliques que importam, pelo destino do link
    document.addEventListener("click", ev => {
      const a = ev.target.closest("a, button");
      if (!a) return;
      const href = a.getAttribute("href") || "";
      if (/\/releases\/latest\/download\/LauncherDoRafa-linux/.test(href)) click("baixar-linux");
      else if (/\/releases\/latest\/download\//.test(href)) click("baixar-windows");
      else if (/\/releases\/?$/.test(href)) click("versoes");
      else if (/discord\.gg|discord\.com/.test(href)) click("discord");
      else if (/github\.com\/RParagon\/Donnie/i.test(href)) click("github-donnie");
      else if (/github\.com\/RParagon\/Launcher-do-rafa\/?$/i.test(href)) click("github");
      else if (href === "#apoiar") click("apoiar");
      else if (a.matches("[data-share]")) click("compartilhar");
      else if (a.matches("[data-method]")) click("doar-" + a.dataset.method);
      else if (a.matches("[data-pix-copy]")) click("pix-copiar");
    }, true);
    return { click };
  })();

  let toastTimer;
  function toast(msg) {
    const el = $("[data-toast]");
    el.textContent = msg; el.hidden = false;
    clearTimeout(toastTimer); toastTimer = setTimeout(() => (el.hidden = true), 2600);
  }
  async function copy(text) {
    try { await navigator.clipboard.writeText(text); return true; }
    catch {
      const ta = Object.assign(document.createElement("textarea"), { value: text });
      document.body.append(ta); ta.select();
      const ok = document.execCommand("copy"); ta.remove(); return ok;
    }
  }

  /* ------------------------------------------------------------------ topo */
  const nav = $(".nav");
  const onScroll = () => nav.classList.toggle("is-solid", scrollY > 24);
  addEventListener("scroll", onScroll, { passive: true }); onScroll();

  const menuBtn = $(".nav__menu"), drawer = $("#menu");
  menuBtn.addEventListener("click", () => {
    const open = menuBtn.getAttribute("aria-expanded") !== "true";
    menuBtn.setAttribute("aria-expanded", open); drawer.hidden = !open;
  });
  drawer.addEventListener("click", (e) => { if (e.target.closest("a")) { menuBtn.setAttribute("aria-expanded", "false"); drawer.hidden = true; } });

  const links = $$(".nav__links a");
  const spy = new IntersectionObserver((entries) => {
    for (const e of entries) if (e.isIntersecting) links.forEach((a) => a.classList.toggle("is-active", a.hash === "#" + e.target.id));
  }, { rootMargin: "-45% 0px -50% 0px" });

  /* ------------------------------------------------------------------ língua do site */
  const langBtn = $("[data-lang-btn]"), langMenu = $("[data-lang-menu]");
  const langButtons = () => Object.entries(I18N.langs).map(([k, v]) =>
    `<button type="button" role="menuitem" data-set-lang="${k}" lang="${v.locale}"${k === I18N.lang ? ' aria-current="true"' : ""}>${esc(v.name)}<small>${v.short}</small></button>`).join("");
  if (langBtn && I18N.langs[I18N.lang]) {
    $("[data-lang-short]").textContent = I18N.langs[I18N.lang].short;
    langMenu.innerHTML = langButtons();
    $("[data-lang-list]").innerHTML = langButtons();
    langBtn.addEventListener("click", (e) => {
      e.stopPropagation();
      const open = langMenu.hidden;
      langMenu.hidden = !open; langBtn.setAttribute("aria-expanded", open);
    });
    document.addEventListener("click", () => { langMenu.hidden = true; langBtn.setAttribute("aria-expanded", "false"); });
    document.addEventListener("click", (e) => {
      const b = e.target.closest("[data-set-lang]");
      if (b) { stats.click("lingua-" + b.dataset.setLang); I18N.set(b.dataset.setLang); }
    });
  }
  // o topo (#baixar) também: lá nenhum item do menu fica marcado (antes ficava o último por onde a pessoa passou)
  ["baixar", "em-alta", "instalar", "placa", "ports", "multiplayer", "assistente", "mods", "novidades", "faq"].forEach((id) => { const s = document.getElementById(id); if (s) spy.observe(s); });

  /* link com #seção (compartilhado, ou F5 parado nela): a página pula antes de os ports, os cards "em alta" e os mods
     chegarem, e eles empurram a seção para baixo. Enquanto a pessoa não mexer, volta para ela a cada mudança de altura */
  if (location.hash.length > 1 && "ResizeObserver" in window) {
    let moved = false;
    const stop = () => { moved = true; };
    ["wheel", "touchstart", "keydown", "mousedown"].forEach((ev) => addEventListener(ev, stop, { once: true, passive: true }));
    const target = () => { try { return document.getElementById(decodeURIComponent(location.hash.slice(1))); } catch { return null; } };
    const keep = new ResizeObserver(() => { const t = !moved && target(); if (t) t.scrollIntoView({ behavior: "instant", block: "start" }); });
    keep.observe(document.body);
    setTimeout(() => keep.disconnect(), 12000);
  }

  /* ------------------------------------------------------------------ sistema: qual botão de download vem primeiro */
  const ua = navigator.userAgent;
  const isMobile = /Android|iPhone|iPad|iPod|Mobile/i.test(ua) || (navigator.maxTouchPoints > 1 && /Macintosh/.test(ua));
  const isLinux = !isMobile && /Linux|X11/.test(ua) && !/Android/.test(ua);
  const isMac = !isMobile && /Mac OS X|Macintosh/.test(ua);
  if (isLinux) {
    $$("[data-download-main]").forEach((a) => (a.href = DL + "LauncherDoRafa-linux-x64"));
    $$("[data-dl-label]").forEach((s) => (s.textContent = t("Baixar para Linux")));
    $("[data-dl-meta]").textContent = t("Placa AMD · grátis");
    $("[data-download-main] use").setAttribute("href", "#i-linux");
    const alt = $("[data-download-alt]");
    alt.href = DL + "LauncherDoRafa.exe"; alt.innerHTML = icon("i-windows") + `<span>${t("Windows 10 e 11")}</span>`;
  }
  if (isMac) {
    $("[data-dl-meta]").textContent = t("O launcher ainda não tem versão para Mac");
  }
  if (isMobile) {
    $(".cta__mobile").hidden = false;
  }
  $$("[data-download]").forEach((a) => a.addEventListener("click", (e) => {
    // o botão do topo leva ao download de verdade no PC; no celular, à seção
    if (!isMobile) { e.preventDefault(); location.href = $("[data-download-main]").href; toast(t("Baixando… abra o arquivo quando terminar.")); }
  }));
  $$("[data-download-main]").forEach((a) => a.addEventListener("click", () => { if (!isMobile) toast(t("Baixando… abra o arquivo quando terminar.")); }));

  $$("[data-share]").forEach((b) => b.addEventListener("click", async (e) => {
    e.preventDefault();
    const data = { title: "Launcher do Rafa", text: t("Todos os ports num launcher só:"), url: location.origin + "/" };
    if (navigator.share) { try { await navigator.share(data); } catch {} }
    else if (await copy(data.url)) toast(t("Link copiado!"));
  }));

  /* ------------------------------------------------------------------ números ao vivo */
  let portsOnline = {};
  async function loadOnline() {
    try {
      const d = await getJSON(SERVER + "/online");
      portsOnline = d.ports || {};
      if (d.servers && typeof d.servers === "object") { mpOurs = d.servers; paintMp(); }
      const playing = d.playing ?? 0, online = d.online ?? 0;
      if (online > 0) {
        $("[data-live-text]").textContent = t("{0} jogando agora · {1} online", nf.format(playing), nf.format(online));
      }
      paintLive();
    } catch {}
  }
  /* ------------------------------------------------------------------ multiplayer (a lista pública do sixm, como o launcher) */
  const SIXM_LIST = "https://sixm-servers.vercel.app/api/servers";
  const SIXM_PROTOCOL = 11; // o mesmo de Sixm.Protocol no launcher: outro protocolo o jogo recusa
  let mpServers = null, mpOurs = {};
  const hasTag = (s, ...t) => s.tags.some((x) => t.includes(String(x).toLowerCase()));
  async function loadMp() {
    try {
      const d = await getJSON(SIXM_LIST, { cache: "no-cache" });
      mpServers = (Array.isArray(d.servers) ? d.servers : [])
        .filter((s) => s && typeof s === "object" && /^[0-9a-f]{64}$/i.test(s.fingerprint || "") && (s.join || (s.address && s.port)))
        .filter((s) => !s.version || s.version === SIXM_PROTOCOL)
        .map((s) => ({
          name: String(s.name || s.join || "").slice(0, 48),
          tags: (Array.isArray(s.tags) ? s.tags : []).filter((t) => typeof t === "string").slice(0, 8),
          players: Array.isArray(s.players) ? s.players.length : 0,
          max: Number.isInteger(s.max_players) ? s.max_players : 0,
          fp: String(s.fingerprint).toLowerCase(),
        }))
        .sort((a, b) => b.players - a.players || a.name.localeCompare(b.name));
      paintMp();
    } catch { if (!mpServers) $("[data-mp]").hidden = true; }
  }
  function paintMp() {
    if (!mpServers) return;
    const box = $("[data-mp]");
    if (!mpServers.length) { box.hidden = true; return; }
    box.hidden = false;
    const playing = mpServers.reduce((n, s) => n + s.players, 0);
    const ours = mpServers.reduce((n, s) => n + (mpOurs[s.fp] || 0), 0);
    $("[data-mp-sum]").textContent = t("{0} servidores · {1} jogando", nf.format(mpServers.length), nf.format(playing)) + (ours ? " · " + t("{0} do launcher", nf.format(ours)) : "");
    $("[data-mp-list]").innerHTML = mpServers.slice(0, 8).map((s) => {
      const badge = hasTag(s, "official") ? `<span class="mp-srv__badge mp-srv__badge--off">${t("Oficial")}</span>`
        : hasTag(s, "rp", "roleplay", "role-play", "role_play") ? '<span class="mp-srv__badge">RP</span>' : "";
      const kind = hasTag(s, "story") ? t("História") : t("Modo livre");
      const tags = [kind, ...s.tags.filter((t) => !["official", "story", "freeroam", "rp", "roleplay"].includes(t.toLowerCase()))].join(" · ");
      const n = mpOurs[s.fp] || 0;
      return `<li class="mp-srv"><p class="mp-srv__name">${esc(s.name)}${badge}</p><span class="mp-srv__tags">${esc(tags)}</span>
        <div class="mp-srv__count${s.players ? "" : " mp-srv__count--empty"}"><strong>${nf.format(s.players)}${s.max ? "/" + nf.format(s.max) : ""}</strong><span>${t("jogando")}</span>${n ? `<span class="mp-srv__ours">${t("{0} do launcher", nf.format(n))}</span>` : ""}</div></li>`;
    }).join("");
  }

  async function loadMeta() {
    try {
      const d = await getJSON(SERVER + "/doar/meta");
      if (d.pcs_30d) $$('[data-stat="pcs"]').forEach((el) => (el.textContent = nf.format(d.pcs_30d)));
      if (d.meta) {
        const pct = Math.max(2, Math.min(100, (d.arrecadado / d.meta) * 100));
        $("[data-goal-raised]").textContent = brl(d.arrecadado);
        $("[data-goal-target]").textContent = brl(d.meta);
        $("[data-goal-count]").textContent = nf.format(d.doacoes);
        const bar = $("[data-goal-bar]");
        bar.setAttribute("aria-valuenow", Math.round(pct));
        bar.firstElementChild.style.width = pct + "%";
      }
      paintSprint(d.sprint && { ...d.sprint, total: d.arrecadado, doacoesTotal: d.doacoes });
      if (d.ativo === false) {
        $("[data-pay-go]").disabled = true;
        $("[data-pay-note]").textContent = t("A caixinha está fechada agora. Volte daqui a pouco!");
      }
    } catch {}
  }
  // a meta da grande atualização: a faixa no topo e o cartão na caixinha. Conta o total da caixinha (decisão de
  // 14/12: chegar a R$ 1.500), mesmo se o servidor ainda contar só o fim de semana. Encerrada sem bater, some;
  // batida, fica o "meta batida" por 2 dias depois do fim
  let sprintData = null;
  function left(ms) {
    const h = Math.max(0, Math.floor(ms / 3600000)), d = Math.floor(h / 24);
    return d > 0 ? t("faltam {0}d {1}h", d, h % 24) : h > 0 ? t("faltam {0}h {1}min", h, Math.floor(ms / 60000) % 60) : t("faltam {0}min", Math.max(1, Math.ceil(ms / 60000)));
  }
  function paintSprint(s) {
    sprintData = s || null;
    const bar = $("[data-sprint]"), card = $("[data-sprint-goal]");
    if (!bar || !card) return;
    if (s && s.total > s.arrecadado) s = { ...s, arrecadado: s.total, doacoes: s.doacoesTotal ?? s.doacoes, batida: s.batida || s.total >= s.meta };
    const now = Date.now(), end = s ? s.ate * 1000 : 0;
    const show = s && s.meta > 0 && (!s.encerrada || (s.batida && now - end < 2 * 86400000));
    bar.hidden = card.hidden = !show;
    if (!show) return;
    const pct = Math.max(2, Math.min(100, (s.arrecadado / s.meta) * 100));
    const leftTxt = s.batida ? t("meta batida!") : s.encerrada ? t("encerrada") : left(end - now);
    const text = s.batida
      ? t("Meta batida! Obrigado a cada um. Na terça tem novidade grande.")
      : t("Vem algo grande na terça! Faltam {0} para {1}: quem puder ajudar, cada real conta.", brl(Math.max(0, s.meta - s.arrecadado)), brl(s.meta));
    bar.classList.toggle("sprint--done", s.batida);
    card.classList.toggle("goal--done", s.batida);
    $("[data-sprint-text]").textContent = text;
    $("[data-sprint-bar]").style.width = pct + "%";
    $("[data-sprint-nums]").textContent = t("{0} de {1}", brl(s.arrecadado), brl(s.meta)) + ` · ${leftTxt}`;
    $("[data-sprint-raised]").textContent = brl(s.arrecadado);
    $("[data-sprint-target]").textContent = brl(s.meta);
    $("[data-sprint-left]").textContent = leftTxt;
    $("[data-sprint-goaltext]").textContent = `${text} ` + (s.doacoes === 1 ? t("1 doação no total.") : t("{0} doações no total.", nf.format(s.doacoes)));
    const gb = $("[data-sprint-goalbar]");
    gb.setAttribute("aria-valuenow", Math.round(pct));
    gb.firstElementChild.style.width = pct + "%";
  }
  setInterval(() => sprintData && paintSprint(sprintData), 30000);
  async function loadGitHub() {
    try {
      const r = await getJSON(`https://api.github.com/repos/${REPO}`);
      if (r.stargazers_count) $$('[data-stat="stars"]').forEach((el) => (el.textContent = nf.format(r.stargazers_count)));
    } catch {}
    try {
      const rel = await getJSON(`https://api.github.com/repos/${REPO}/releases/latest`);
      const v = (rel.tag_name || "").replace(/^launcher-/, "");
      const exe = (rel.assets || []).find((a) => a.name === (isLinux ? "LauncherDoRafa-linux-x64" : "LauncherDoRafa.exe"));
      if (v && !isMac) {
        const mb = exe ? ` · ${Math.round(exe.size / 1048576)} MB` : "";
        $("[data-dl-meta]").textContent = `${v}${mb} · ${isLinux ? t("placa AMD") : t("Windows 10 e 11")} · ${t("grátis")}`;
      }
    } catch {}
  }

  /* ------------------------------------------------------------------ ports */
  const VENDOR = { nvidia: "NVIDIA", amd: "AMD", both: "NVIDIA · AMD", linux: "Linux · AMD" };
  const STATUS = { beta: "Beta", alpha: "Alpha", novo: t("Novo"), teste: t("Em teste") };
  const MODS1 = () => `<span class="is-mod">${t("Mods em 1 clique")}</span>`;
  const playingNow = (n) => n ? t("{0} jogando agora", nf.format(n)) : t("Ninguém jogando agora");
  let PORTS = [], filter = "all", sortBy = "live";
  const played = {}; // "7" e "30": por port, { pcs, horas } (do /ports/jogados)
  const playedOf = (k) => (played[sortBy] && played[sortBy][k]) || null;
  const liveOf = (k) => (portsOnline[k] && portsOnline[k].playing) || 0;

  function portCard(p) {
    const n = liveOf(p.key);
    return `<article class="port" style="--c:${esc(p.color)}" data-key="${esc(p.key)}">
      <div class="port__top">
        <div><div class="port__vendor">${VENDOR[p.vendor] || ""}</div><h3 class="port__name">${esc(p.name)}</h3><div class="port__by">${t("por {0}", esc(p.by))}</div></div>
        ${p.status ? `<span class="port__status port__status--${p.status}">${STATUS[p.status]}</span>` : ""}
      </div>
      <p class="port__desc">${esc(t(p.desc))}</p>
      <div class="port__tags">${p.tags.map((x) => `<span>${esc(t(x))}</span>`).join("")}${p.mods ? MODS1() : ""}</div>
      ${sortBy !== "live" ? `<p class="port__played">${playedOf(p.key) ? `<strong>${t("{0} PCs", nf.format(playedOf(p.key).pcs))}</strong> · ${t("{0} h jogadas em {1} dias", nf.format(Math.round(playedOf(p.key).horas)), sortBy)}` : t("Pouca gente jogou nos últimos {0} dias", sortBy)}</p>` : ""}
      <div class="port__foot">
        <span class="port__live ${n ? "is-on" : ""}" data-live="${esc(p.key)}"><span class="dot ${n ? "dot--ok" : "dot--none"}"></span>${playingNow(n)}</span>
        <a class="port__link" href="${esc(p.url)}" rel="noopener">${t("Código")} ${icon("i-external")}</a>
      </div>
    </article>`;
  }
  function renderPorts() {
    const main = PORTS.filter((p) => p.group === "main");
    const old = PORTS.filter((p) => p.group === "old");
    const pass = (p) => filter === "all" ? true
      : filter === "live" ? liveOf(p.key) > 0
      : filter === "linux" ? p.vendor === "linux"
      : p.vendor === filter || p.vendor === "both";
    let list = main.filter(pass);
    // a ordem: quem tem mais gente jogando agora primeiro (como o PRINCIPAIS do launcher), Linux no fim
    // ou, escolhido em "Ordenar por", os mais jogados (PCs nos últimos dias, depois as horas)
    const pcs = (k) => (playedOf(k) || {}).pcs || 0, hrs = (k) => (playedOf(k) || {}).horas || 0;
    list.sort((a, b) => (a.vendor === "linux") - (b.vendor === "linux")
      || (sortBy === "live" ? liveOf(b.key) - liveOf(a.key) : pcs(b.key) - pcs(a.key) || hrs(b.key) - hrs(a.key) || liveOf(b.key) - liveOf(a.key)));
    $("[data-ports]").innerHTML = list.length ? list.map(portCard).join("") : `<p class="muted">${t("Nenhum port neste filtro agora.")}</p>`;
    $("[data-ports-old]").innerHTML = old.map(portCard).join("");
    $("[data-old-count]").textContent = `(${old.length})`;
  }
  function renderDonnie() {
    const fam = PORTS.filter((p) => p.group === "donnie");
    $("[data-donnie-list]").innerHTML = fam.map((p) => {
      const n = liveOf(p.key);
      return `<li><strong>${esc(p.name)}</strong><span><span class="dot ${n ? "dot--ok" : "dot--none"}"></span>${n ? playingNow(n) : (VENDOR[p.vendor] + " · " + STATUS[p.status])}</span></li>`;
    }).join("");
  }
  function paintLive() {
    if (!PORTS.length) return;
    renderDonnie();
    $$("[data-live]").forEach((el) => {
      const n = liveOf(el.dataset.live);
      el.classList.toggle("is-on", n > 0);
      el.innerHTML = `<span class="dot ${n ? "dot--ok" : "dot--none"}"></span>${playingNow(n)}`;
    });
    if (filter === "live") renderPorts();
    renderHot();
  }
  $("[data-ports-more]").addEventListener("click", (e) => { $("[data-ports]").classList.remove("is-short"); e.currentTarget.remove(); });
  $("[data-filters]").addEventListener("click", (e) => {
    const b = e.target.closest("button"); if (!b) return;
    filter = b.dataset.filter;
    $$("[data-filters] button").forEach((x) => x.setAttribute("aria-selected", x === b));
    renderPorts();
  });
  async function loadPlayed(days) {
    if (played[days]) return true;
    try { played[days] = (await getJSON(`${SERVER}/ports/jogados?dias=${days}`)).ports || {}; return true; } catch { return false; }
  }
  $("[data-sort]").addEventListener("change", async (e) => {
    const v = e.target.value;
    if (v !== "live" && !(await loadPlayed(v))) { e.target.value = sortBy; return; }
    sortBy = v;
    renderPorts();
  });
  // a opção só aparece com o servidor já tendo o /ports/jogados
  loadPlayed("7").then((ok) => { if (ok) { $("[data-sortby]").hidden = false; renderHot(); } });
  async function loadPorts() {
    try {
      PORTS = await getJSON("/data/ports.json");
      const windows = PORTS.filter((p) => p.vendor !== "linux").length;
      $$('[data-stat="ports"]').forEach((el) => (el.textContent = windows));
      $("[data-more-ports]").textContent = windows - 5;
      renderPorts(); renderDonnie(); renderHot();
    } catch { $("[data-ports]").innerHTML = `<p class="muted">${t("Não deu para carregar a lista agora.")}</p>`; }
  }

  /* ------------------------------------------------------------------ em alta (ao vivo) + PortWatch */
  // sem ninguém online ainda (ou sem servidor): a ordem de hoje no PortWatch e no painel
  const HOT_FALLBACK = ["vodka", "larp", "larpamd", "clancy", "donnie", "larpice", "darner", "vamd"];
  let PW = null;
  const pwOf = (p) => {
    if (!PW || !p.pw) return null;
    return Object.values(PW.builds || {}).find((b) => b.repo === p.pw || b.name === p.pw) || null;
  };
  // port que o PortWatch não acompanha (Sherex AMD): os números vêm de quem joga pelo launcher
  const health = {};
  function loadHealth(key) {
    if (key in health) return;
    health[key] = null;
    getJSON(`${SERVER}/recomenda?gpu=&port=${encodeURIComponent(key)}`).then((d) => {
      let sessions = 0, failed = 0;
      for (const v of d.versions || []) { sessions += v.sessions || 0; failed += v.failed || 0; }
      health[key] = { sessions, failed };
      renderHot();
    }).catch(() => {});
  }
  function launcherBox(p) {
    loadHealth(p.key);
    const h = health[p.key], w = played["7"] && played["7"][p.key];
    const cells = [];
    if (h && h.sessions >= 20) cells.push(`<div><strong>${pct(1 - h.failed / h.sessions)}</strong><span>${t("partidas sem cair")}</span></div>`);
    if (w && w.pcs) cells.push(`<div><strong>${nf.format(w.pcs)}</strong><span>${t("PCs em {0} dias", 7)}</span></div>`);
    if (w && w.horas) cells.push(`<div><strong>${nf.format(Math.round(w.horas))}</strong><span>${t("horas em {0} dias", 7)}</span></div>`);
    if (!cells.length) return "";
    return `<div class="pwstats">${cells.join("")}<span class="pwstats__src">${t("No launcher")}</span></div>`;
  }
  function pwBox(p) {
    const b = pwOf(p);
    if (!b || !b.testers) return p.pw ? "" : launcherBox(p);
    const cells = [];
    if (typeof b.worksShare === "number" && b.worksShare > 0) cells.push(`<div><strong>${pct(b.worksShare)}</strong><span>${t("dizem que funciona")}</span></div>`);
    if (Array.isArray(b.fpsRange)) cells.push(`<div><strong>~${Math.round((b.fpsRange[0] + b.fpsRange[1]) / 2)}</strong><span>${t("FPS nos relatos")}</span></div>`);
    cells.push(`<div><strong>${nf.format(b.testers)}</strong><span>${t("testers")}</span></div>`);
    return `<div class="pwstats">${cells.join("")}<span class="pwstats__src">${t("No PortWatch")}${b.burst ? ` · <strong style='color:#fff'>${t("em alta lá também")}</strong>` : ""}</span></div>`;
  }
  function hotList() {
    const pool = PORTS.filter((p) => p.vendor !== "linux" && p.group !== "old");
    const anyLive = pool.some((p) => liveOf(p.key) > 0);
    const order = (k) => { const i = HOT_FALLBACK.indexOf(k); return i < 0 ? 99 : i; };
    return pool.slice().sort((a, b) => anyLive ? liveOf(b.key) - liveOf(a.key) || order(a.key) - order(b.key) : order(a.key) - order(b.key));
  }
  function renderHot() {
    if (!PORTS.length) return;
    const list = hotList();
    const total = Object.values(portsOnline).reduce((s, x) => s + (x.playing || 0), 0);
    const dl = $("[data-download-main]").href;
    $("[data-hot]").innerHTML = list.slice(0, 3).map((p, i) => {
      const n = liveOf(p.key);
      const share = total ? Math.max(3, Math.round((n / total) * 100)) : 0;
      return `<article class="hot-card" style="--c:${esc(p.color)}" data-rank="${i + 1}">
        <div class="hot-card__top">${i === 0 ? `<span class="hot-card__badge">${t("Nº 1 agora")}</span>` : ""}<span class="hot-card__vendor">${VENDOR[p.vendor] || ""}</span></div>
        <div><h3 class="hot-card__name">${esc(p.name.split(" · ")[0])}</h3></div>
        ${p.aka ? `<div class="hot-card__aka">${t("Também conhecido como {0}", `<strong>${esc(p.aka)}</strong>`)} · ${t("por {0}", esc(p.by))}</div>` : `<div class="hot-card__aka">${t("por {0}", esc(p.by))}</div>`}
        ${n ? `<div class="hot-card__live"><strong>${nf.format(n)}</strong><span>${t("jogando agora pelo launcher")}${share ? " · " + t("{0}% de todos", share) : ""}</span></div><div class="hot-card__bar"><span style="width:${share}%"></span></div>` : ""}
        <p class="hot-card__desc">${esc(t(p.desc))}</p>
        ${pwBox(p)}
        <div class="hot-card__chips">${p.tags.map((x) => `<span>${esc(t(x))}</span>`).join("")}${p.mods ? MODS1() : ""}</div>
        <div class="hot-card__actions">
          <a class="btn btn--primary btn--sm" href="${esc(dl)}">${icon("i-download")}${t("Jogar pelo launcher")}</a>
          <a class="btn btn--ghost btn--sm" href="${esc(p.url)}" rel="noopener">${t("Código")} ${icon("i-external")}</a>
        </div>
      </article>`;
    }).join("");
    $("[data-hot-more]").innerHTML = list.slice(3, 7).map((p, i) => {
      const n = liveOf(p.key);
      return `<div class="hot-mini" style="--c:${esc(p.color)}"><span class="hot-mini__pos">${i + 4}</span><div><strong>${esc(p.name.split(" · ")[0])}</strong><span><span class="dot ${n ? "dot--ok" : "dot--none"}"></span>${n ? playingNow(n) : (VENDOR[p.vendor] || "")}</span></div></div>`;
    }).join("");
  }
  async function loadPortWatch() {
    // a Netlify repassa o arquivo público do PortWatch pelo próprio domínio do site (o deles não libera CORS)
    try { PW = await getJSON("/portwatch.json", {}, 12000); renderHot(); } catch {}
  }

  /* ------------------------------------------------------------------ mods */
  async function loadMods() {
    try {
      const mods = await getJSON("/data/mods.json");
      $("[data-mod-count]").textContent = mods.length;
      const box = $("[data-mods]");
      box.innerHTML = mods.map((m) => `<article class="mod">
        <span class="mod__kind">${esc(t(m.kind))}</span>
        <h4 class="mod__name">${esc(m.name)}</h4>
        <span class="mod__by">${t("por {0}", esc(m.by))}</span>
        <p>${esc(t(m.desc))}</p>
        ${m.needs.length ? `<span class="mod__needs">${t("Precisa do {0} (o launcher instala junto)", m.needs.map(esc).join(" + "))}</span>` : ""}
        <div class="mod__foot"><span>${esc(t(m.where))}</span><a href="https://github.com/${esc(m.repo)}" rel="noopener">${t("Página")} ${icon("i-external")}</a></div>
      </article>`).join("");
      if (matchMedia("(max-width: 640px)").matches) {
        box.classList.add("is-short");
        const more = document.createElement("button");
        more.className = "btn btn--ghost";
        more.style.cssText = "display:flex;margin:16px auto 0";
        more.textContent = t("Ver todos os mods");
        more.addEventListener("click", () => { box.classList.toggle("is-short", false); more.hidden = true; });
        box.after(more);
      }
    } catch {}
  }

  /* ------------------------------------------------------------------ qual port para a minha placa */
  const GPUS = ["RTX 5090", "RTX 5080", "RTX 5070 Ti", "RTX 5070", "RTX 5060 Ti", "RTX 5060", "RTX 4090", "RTX 4080", "RTX 4070 Ti", "RTX 4070 SUPER", "RTX 4070", "RTX 4060 Ti", "RTX 4060", "RTX 3090", "RTX 3080", "RTX 3070 Ti", "RTX 3070", "RTX 3060 Ti", "RTX 3060", "RTX 3050", "RTX 2080 Ti", "RTX 2080 SUPER", "RTX 2070 SUPER", "RTX 2070", "RTX 2060 SUPER", "RTX 2060", "GTX 1660 SUPER", "GTX 1660 Ti", "GTX 1660", "GTX 1650", "GTX 1080 Ti", "GTX 1070", "GTX 1060",
    "RX 9070 XT", "RX 9070", "RX 9060 XT", "RX 7900 XTX", "RX 7900 XT", "RX 7800 XT", "RX 7700 XT", "RX 7600 XT", "RX 7600", "RX 6950 XT", "RX 6900 XT", "RX 6800 XT", "RX 6800", "RX 6750 XT", "RX 6700 XT", "RX 6650 XT", "RX 6600 XT", "RX 6600", "RX 6500 XT", "RX 580", "Arc B580", "Arc A770", "Arc A750"];
  $("#gpu-list").innerHTML = GPUS.map((g) => `<option value="${g}">`).join("");

  function detectGPU() {
    try {
      const gl = document.createElement("canvas").getContext("webgl");
      const ext = gl && gl.getExtension("WEBGL_debug_renderer_info");
      if (!ext) return "";
      let r = gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) || "";
      // "ANGLE (NVIDIA, NVIDIA GeForce RTX 3060 (0x00002504) Direct3D11 vs_5_0 ps_5_0, D3D11)"
      const m = r.match(/ANGLE \([^,]+,\s*([^,]+?)(?:\s*\(0x[0-9a-f]+\))?(?:\s+Direct3D.*|\s+OpenGL.*)?,/i);
      if (m) r = m[1];
      r = r.replace(/\/PCIe.*$|\s*\(TM\)|\(R\)|Series|Laptop GPU|with Max-Q Design/gi, " ").replace(/\s+/g, " ").trim();
      if (!/(rtx|gtx|geforce|radeon|rx\s?\d|arc\s?[ab]\d)/i.test(r)) return "";
      return r;
    } catch { return ""; }
  }
  const vendorOf = (g) => /rtx|gtx|geforce|nvidia|quadro|titan/i.test(g) ? "nvidia" : /radeon|\brx\s?\d|amd/i.test(g) ? "amd" : /arc|intel/i.test(g) ? "intel" : "";
  // limite de baixo do intervalo de Wilson: 3 partidas sem cair não valem tanto quanto 3.000
  function wilson(ok, n, z = 1.64) {
    if (!n) return 0;
    const p = ok / n, d = 1 + z * z / n;
    return (p + z * z / (2 * n) - z * Math.sqrt((p * (1 - p) + z * z / (4 * n)) / n)) / d;
  }
  const pct = (x) => Math.round(x * 100) + "%";

  let gpuReq = 0;
  async function lookupGPU(gpu) {
    const out = $("[data-gpu-out]");
    const req = ++gpuReq;
    out.innerHTML = `<div class="gpu__empty"><span class="spinner" aria-hidden="true"></span><p>${t("Procurando quem joga com {0}…", `<strong>${esc(gpu)}</strong>`)}</p></div>`;
    try {
      const d = await getJSON(`${SERVER}/compat?gpu=${encodeURIComponent(gpu)}`);
      if (req !== gpuReq) return;
      const vendor = vendorOf(gpu);
      const byKey = Object.fromEntries(PORTS.map((p) => [p.key, p]));
      const rows = Object.entries(d.ports || {})
        .map(([k, s]) => ({ k, s, p: byKey[k] }))
        .filter(({ p, s }) => p && p.vendor !== "linux" && s.sessions >= 5 && s.pcs_ok >= 2)
        .filter(({ p }) => !vendor || p.vendor === "both" || p.vendor === vendor)
        .map((r) => {
          const ok = r.s.sessions - r.s.crashes;
          const opened = r.s.pcs_ok / Math.max(1, r.s.pcs_ok + r.s.pcs_fail);
          // quanta gente já testou também conta: 11 PCs sem queda não passam na frente de 235 com 92%
          const tested = r.s.pcs_ok / (r.s.pcs_ok + 12);
          return { ...r, stab: ok / r.s.sessions, opened, score: wilson(ok, r.s.sessions) * opened * tested };
        })
        .sort((a, b) => b.score - a.score || b.s.pcs_ok - a.s.pcs_ok)
        .slice(0, 5);
      if (!rows.length) {
        out.innerHTML = `<div class="gpu__empty">${icon("i-gpu", "i i--xl")}<p>${t("Ainda tem pouca gente com {0} no launcher para comparar. Baixe e deixe o launcher sugerir pela sua placa: ele também confere a memória e a RAM do seu PC.", `<strong>${esc(gpu)}</strong>`)}</p></div>`;
        return;
      }
      const total = Object.values(d.ports || {}).reduce((s, x) => s + (x.pcs_ok || 0), 0);
      out.innerHTML = `<p class="gpu__title">${t("Com {0}, nos últimos 60 dias:", `<strong>${esc(gpu)}</strong>`)}</p>` + rows.map((r, i) => `
        <div class="rec ${i === 0 ? "rec--top" : ""}">
          <div class="rec__pos">${i + 1}</div>
          <div>
            <div class="rec__name" style="color:#fff">${esc(r.p.name)}${i === 0 ? `<span class="rec__badge">${t("MAIS INDICADO")}</span>` : ""}</div>
            <div class="rec__meta">
              <span>${icon("i-gpu")}${t("{0} PCs jogaram", nf.format(r.s.pcs_ok))}</span>
              ${r.s.fps ? `<span>${icon("i-chart")}${t("~{0} FPS em média", Math.round(r.s.fps))}</span>` : ""}
              ${r.s.hours >= 1 ? `<span>${t("{0} h jogadas", nf.format(Math.round(r.s.hours)))}</span>` : ""}
            </div>
          </div>
          <div class="rec__stab"><strong style="color:${r.stab >= .85 ? "var(--green)" : r.stab >= .7 ? "var(--yellow)" : "var(--pink-2)"}">${pct(r.stab)}</strong><span>${t("das partidas sem cair")}</span></div>
        </div>`).join("") +
        `<p class="gpu__foot">${t("{0} PCs com essa placa no total. A ordem leva em conta as partidas sem cair, os PCs em que o port abriu e quanta gente já testou. O FPS muda muito com a RAM, o preset e o lugar do mapa.", nf.format(total))}</p>`;
    } catch {
      if (req === gpuReq) out.innerHTML = `<div class="gpu__empty">${icon("i-gpu", "i i--xl")}<p>${t("Não deu para falar com o servidor agora. Tente de novo daqui a pouco.")}</p></div>`;
    }
  }
  $("[data-gpu-form]").addEventListener("submit", (e) => {
    e.preventDefault();
    const g = $("#gpu-input").value.trim();
    if (g) lookupGPU(g);
  });
  const detected = isMobile ? "" : detectGPU();
  if (detected) {
    $("#gpu-input").value = detected;
    $("[data-gpu-hint]").innerHTML = t("Pelo navegador, a sua placa parece ser a {0}. Se não for, troque ali em cima.", `<strong>${esc(detected)}</strong>`);
  }

  /* ------------------------------------------------------------------ telas do launcher */
  $("[data-tour]").addEventListener("click", (e) => {
    const b = e.target.closest("[data-shot]"); if (!b) return;
    $$("[data-tour] [data-shot]").forEach((x) => x.setAttribute("aria-selected", x === b));
    const img = $("[data-tour-img]");
    img.classList.add("is-loading");
    const next = new Image();
    next.onload = () => { img.src = next.src; img.alt = t(b.dataset.alt); img.classList.remove("is-loading"); };
    next.src = `/assets/img/telas/${b.dataset.shot}.webp`;
  });
  // deixa as próximas telas já no cache depois que a página carregou
  addEventListener("load", () => setTimeout(() => $$("[data-shot]").forEach((b) => { new Image().src = `/assets/img/telas/${b.dataset.shot}.webp`; }), 1500));

  /* ------------------------------------------------------------------ caixinha */
  // pix: o Pix do Mercado Pago; card: o cartão em dólar pelo Stripe, com o formulário deles aqui mesmo (o servidor
  // manda a chave pública em /doar/ativo); link: a página de doação de quem é de fora (ex.: Ko-fi; o valor é escolhido
  // lá), quando não tem o cartão. O PayPal saiu em 14/12/2026.
  let method = "pix", amount = 10, payId = null, payReq = 0, pollTimer = null, donateLink = null, donateLinkName = "";
  let cardKey = null, cardCurrency = "usd", stripeJs = null, checkout = null;
  // os valores de cada jeito: [botões, o marcado, o máximo do "Outro"]
  const AMOUNTS = { pix: [[5, 10, 20, 50], 10, 1000], card: [[2, 5, 10, 20], 5, 500] };
  const money = (v) => method === "card" ? (cardCurrency === "usd" ? "$" + v : v + " " + cardCurrency.toUpperCase()) : "R$ " + v;
  function payLabel() {
    $("[data-pay-label]").textContent = method === "pix" ? t("Gerar Pix de R$ {0}", amount)
      : method === "card" ? t("Doar {0} com cartão", money(amount))
      : donateLinkName ? t("Doar pelo {0}", donateLinkName) : t("Abrir a página de doação");
    $("[data-amounts]").hidden = method === "link";
  }
  function paintAmounts() {
    const a = AMOUNTS[method]; if (!a) return;
    amount = a[1];
    $$("[data-amounts] [data-v]").forEach((b, i) => {
      b.dataset.v = a[0][i]; b.textContent = money(a[0][i]); b.setAttribute("aria-checked", a[0][i] === a[1]);
    });
    const o = $("[data-other]"); o.value = ""; o.max = a[2]; o.classList.remove("is-on");
  }
  function closeCard() {
    if (checkout) { try { checkout.destroy(); } catch {} checkout = null; }
    $("[data-card]").hidden = true;
  }
  function resetPay() {
    payReq++; payId = null; clearTimeout(pollTimer);
    closeCard();
    $("[data-pix]").hidden = true; $("[data-thanks]").hidden = true;
    $("[data-pay-go]").hidden = false; $("[data-pay-note]").hidden = false;
  }
  // o script do Stripe só carrega quando alguém vai pagar com cartão
  function loadStripe() {
    return stripeJs ||= new Promise((ok, no) => {
      const s = document.createElement("script");
      s.src = "https://js.stripe.com/v3/";
      s.onload = () => window.Stripe ? ok(window.Stripe) : no();
      s.onerror = () => { stripeJs = null; s.remove(); no(); };
      document.head.appendChild(s);
    });
  }
  $("[data-amounts]").addEventListener("click", (e) => {
    const b = e.target.closest("[data-v]"); if (!b) return;
    amount = +b.dataset.v; $("[data-other]").value = ""; $("[data-other]").classList.remove("is-on");
    $$("[data-amounts] [data-v]").forEach((x) => x.setAttribute("aria-checked", x === b));
    resetPay(); payLabel();
  });
  $("[data-other]").addEventListener("input", (e) => {
    const v = Math.floor(+e.target.value);
    if (v >= 1) {
      amount = Math.min((AMOUNTS[method] || AMOUNTS.pix)[2], v); e.target.classList.add("is-on");
      $$("[data-amounts] [data-v]").forEach((x) => x.setAttribute("aria-checked", "false"));
      resetPay(); payLabel();
    }
  });
  $(".pay__tabs").addEventListener("click", (e) => {
    const b = e.target.closest("[data-method]"); if (!b) return;
    method = b.dataset.method;
    $$(".pay__tabs button").forEach((x) => x.setAttribute("aria-selected", x === b));
    $("[data-pay-go] use").setAttribute("href", method === "link" ? "#i-external" : "#i-heart");
    resetPay(); paintAmounts(); payLabel();
  });

  function renderQR(text) {
    const box = $("[data-pix-qr]");
    if (typeof window.qrcode !== "function") { box.textContent = t("QR indisponível: use o copia e cola."); return; }
    const qr = window.qrcode(0, "M"); qr.addData(text); qr.make();
    box.innerHTML = qr.createSvgTag({ cellSize: 6, margin: 0, scalable: true });
  }
  function poll(id, req, started = Date.now(), status = "[data-pix-status]") {
    pollTimer = setTimeout(async () => {
      if (req !== payReq) return;
      try {
        const st = await getJSON(`${SERVER}/doar/status?id=${encodeURIComponent(id)}`);
        if (req !== payReq) return;
        if (st.status === "approved") return paid();
        if (["rejected", "cancelled", "expired"].includes(st.status)) {
          $(status).innerHTML = t("O pagamento não foi concluído. Nada foi cobrado.");
          return;
        }
      } catch {}
      if (Date.now() - started < 30 * 60 * 1000) poll(id, req, started, status);
    }, 5000);
  }
  function paid() {
    $("[data-pix]").hidden = true; closeCard();
    $("[data-thanks]").hidden = false;
    loadMeta(); loadMural();
    toast(t("Recebido! Valeu demais ❤"));
  }
  $("[data-pay-go]").addEventListener("click", async () => {
    const btn = $("[data-pay-go]");
    const req = ++payReq; clearTimeout(pollTimer);
    btn.disabled = true;
    const label = $("[data-pay-label]").textContent;
    if (method === "link") {
      if (donateLink) window.open(donateLink, "_blank", "noopener");
      btn.disabled = false;
      return;
    }
    $("[data-pay-label]").textContent = method === "card" ? t("Abrindo o pagamento…") : t("Gerando o Pix…");
    try {
      if (method === "card") {
        const [r, Stripe] = await Promise.all([postJSON("/doar/cartao", { valor: amount }), loadStripe()]);
        if (req !== payReq) return;
        payId = r.id;
        closeCard();
        const st = $("[data-card-status]");
        st.className = "pix__status";
        st.innerHTML = `<span class="spinner" aria-hidden="true"></span>${t("Esperando o pagamento… a tela muda sozinha quando cair.")}`;
        $("[data-card]").hidden = false; btn.hidden = true; $("[data-pay-note]").hidden = true;
        checkout = await Stripe(cardKey).initEmbeddedCheckout({
          fetchClientSecret: async () => r.segredo,
          // pagou: confere logo no servidor, sem esperar a próxima volta
          onComplete: () => { if (req === payReq) { clearTimeout(pollTimer); poll(r.id, req, Date.now(), "[data-card-status]"); } },
        });
        if (req !== payReq) { checkout.destroy(); checkout = null; return; }
        checkout.mount("[data-card-mount]");
        poll(r.id, req, Date.now(), "[data-card-status]");
      } else {
        const r = await postJSON("/doar", { valor: amount });
        if (req !== payReq) return;
        payId = r.id;
        renderQR(r.pix);
        $("[data-pix-value]").textContent = brl(r.valor);
        $("[data-pix-copy]").onclick = async () => { if (await copy(r.pix)) toast(t("Pix copiado! Cole no app do banco.")); };
        $("[data-pix-status]").className = "pix__status";
        $("[data-pix-status]").innerHTML = `<span class="spinner" aria-hidden="true"></span>${t("Esperando o pagamento… a tela muda sozinha quando cair.")}`;
        $("[data-pix]").hidden = false; btn.hidden = true; $("[data-pay-note]").hidden = true;
        poll(r.id, req);
      }
    } catch (err) {
      if (method === "card" && req === payReq) { closeCard(); btn.hidden = false; $("[data-pay-note]").hidden = false; }
      $("[data-pay-note]").textContent = (err && err.data && err.data.erro) ? t("Não deu agora: {0}.", err.data.erro) : t("Não deu para falar com a caixinha agora. Tente de novo daqui a pouco.");
    } finally {
      btn.disabled = false;
      if (req === payReq) $("[data-pay-label]").textContent = label;
    }
  });
  $("[data-thanks]").addEventListener("submit", async (e) => {
    e.preventDefault();
    const f = e.target, note = $("[data-thanks-note]");
    const mensagem = f.mensagem.value.trim();
    if (mensagem.length < 2) { note.textContent = t("Escreva uma mensagem."); return; }
    try {
      await postJSON("/doar/mensagem", { id: payId, apelido: f.apelido.value.trim(), mensagem });
      note.textContent = t("✓ No mural! Valeu demais.");
      f.querySelector("button").disabled = true;
      loadMural();
    } catch (err) {
      note.textContent = (err && err.data && err.data.erro) ? err.data.erro : t("Não deu para mandar agora.");
    }
  });
  (async () => {
    try {
      const d = await getJSON(SERVER + "/doar/ativo");
      if (d.cartao === true && typeof d.cartao_chave === "string" && d.cartao_chave.startsWith("pk_")) {
        cardKey = d.cartao_chave;
        if (typeof d.moeda_cartao === "string" && /^[a-z]{3}$/i.test(d.moeda_cartao)) cardCurrency = d.moeda_cartao.toLowerCase();
        const tab = $('[data-method="link"]');
        tab.dataset.method = "card"; tab.hidden = false;
        // quem é de fora já abre no cartão; o Pix fica a um clique
        if (d.pix === false || I18N.lang !== "pt") tab.click();
      } else if (typeof d.link === "string" && d.link.startsWith("https://")) {
        donateLink = d.link;
        donateLinkName = (d.link_nome || "").slice(0, 24);
        $('[data-method="link"]').hidden = false;
        if (d.pix === false) $('[data-method="link"]').click();
      }
    } catch {}
  })();

  /* ------------------------------------------------------------------ mural */
  function ago(ts) {
    const s = Date.now() / 1000 - ts;
    if (s < 3600) return t("há {0} min", Math.max(1, Math.round(s / 60)));
    if (s < 86400) return t("há {0} h", Math.round(s / 3600));
    if (s < 172800) return t("ontem");
    return t("há {0} dias", Math.round(s / 86400));
  }
  async function loadMural() {
    const list = $("[data-mural]");
    try {
      const d = await getJSON(SERVER + "/doar/mural");
      const msgs = (d.mensagens || []).slice(0, 30);
      if (!msgs.length) { list.innerHTML = `<li><p class="mural__msg">${t("Ainda vazio. Que tal ser o primeiro?")}</p></li>`; return; }
      list.innerHTML = msgs.map((m) => {
        const reacts = Object.entries(m.reacoes || {}).filter(([, n]) => n > 0).map(([e, n]) => `<span>${esc(e)} ${n}</span>`).join("");
        return `<li><div class="mural__who"><strong>${esc(m.nick || t("Anônimo"))}</strong><time>${ago(m.ts)}</time></div><p class="mural__msg">${esc(m.msg)}</p>${reacts ? `<div class="mural__react">${reacts}</div>` : ""}</li>`;
      }).join("");
    } catch {
      list.innerHTML = `<li><p class="mural__msg muted">${t("O mural não carregou agora.")}</p></li>`;
    }
  }

  /* ------------------------------------------------------------------ novidades (do NOVIDADES.md do repositório) */
  function inline(md) {
    return esc(md)
      .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
      .replace(/`([^`]+)`/g, "<code>$1</code>")
      .replace(/\[([^\]]+)\]\((https?:[^)\s]+)\)/g, '<a href="$2" rel="noopener">$1</a>');
  }
  async function loadNews() {
    const box = $("[data-news]");
    try {
      const r = await fetch(RAW_NEWS, { cache: "no-cache" });
      if (!r.ok) throw 0;
      const md = await r.text();
      // só as versões publicadas (a seção "Próxima versão" fica de fora)
      const parts = md.split(/^## /m).slice(1).filter((p) => /^v\d/.test(p)).slice(0, 3);
      const html = parts.map((part, i) => {
        const [head, ...rest] = part.split("\n");
        const [ver, date] = head.split("·").map((s) => s.trim());
        const items = rest.filter((l) => /^- /.test(l)).map((l) => l.slice(2).trim());
        const shown = items.slice(0, 5);
        const li = shown.map((t) => {
          const m = t.match(/^(\p{Extended_Pictographic}️?)\s*(.*)$/u);
          return `<li><span class="em" aria-hidden="true">${m ? m[1] : "•"}</span><span>${inline(m ? m[2] : t)}</span></li>`;
        }).join("");
        return `<article class="release ${i === 0 ? "release--latest" : ""}">
          <div class="release__head"><span class="release__v">${esc(ver)}${i === 0 ? `<span class="release__tag">${t("NOVA")}</span>` : ""}</span><span class="release__date">${esc(date || "")}</span></div>
          <ul>${li}</ul>
          ${items.length > shown.length ? `<p class="more">${t("+ {0} mudanças nesta versão", items.length - shown.length)}</p>` : ""}
        </article>`;
      }).join("");
      if (!html) throw 0;
      // as novidades são escritas em português: nas outras línguas, um aviso
      box.innerHTML = (I18N.lang === "pt" ? "" : `<p class="news__note muted">${t("As novidades são escritas em português.")}</p>`) + html;
      const v = parts[0].split("\n")[0].split("·")[0].trim();
      $("[data-latest-version]").textContent = t("da {0}", v);
    } catch {
      box.innerHTML = `<p class="muted">${t("Não deu para carregar agora. Veja o {0}.", `<a href="https://github.com/${REPO}/blob/main/NOVIDADES.md" rel="noopener">${t("histórico no GitHub")}</a>`)}</p>`;
    }
  }

  /* ------------------------------------------------------------------ entrada suave */
  if ("IntersectionObserver" in window && !matchMedia("(prefers-reduced-motion: reduce)").matches) {
    const els = $$(".section__head, .step, .reqs, .gpu, .featured, .tour, .features li, .goal, .pay, .mural, .faq details, .release");
    els.forEach((el) => el.classList.add("reveal"));
    const io = new IntersectionObserver((entries) => entries.forEach((e) => { if (e.isIntersecting) { e.target.classList.add("is-in"); io.unobserve(e.target); } }), { rootMargin: "0px 0px -8% 0px" });
    els.forEach((el) => io.observe(el));
  }

  /* ------------------------------------------------------------------ começa */
  loadPorts().then(() => { loadOnline(); if (detected) lookupGPU(detected); });
  loadMeta(); loadGitHub(); loadMural(); loadMods();
  const hotIO = new IntersectionObserver((e) => { if (e[0].isIntersecting) { hotIO.disconnect(); loadPortWatch(); } }, { rootMargin: "800px" });
  hotIO.observe($("#em-alta"));
  // as novidades só quando chegar perto (é um arquivo grande)
  const newsIO = new IntersectionObserver((e) => { if (e[0].isIntersecting) { newsIO.disconnect(); loadNews(); } }, { rootMargin: "600px" });
  newsIO.observe($("#novidades"));
  const mpIO = new IntersectionObserver((e) => { if (e[0].isIntersecting) { mpIO.disconnect(); loadMp(); setInterval(() => { if (!document.hidden) loadMp(); }, 30000); } }, { rootMargin: "600px" });
  mpIO.observe($("#multiplayer"));
  setInterval(() => { if (!document.hidden) loadOnline(); }, 60000);
  setInterval(() => { if (!document.hidden) loadMural(); }, 120000);
});
