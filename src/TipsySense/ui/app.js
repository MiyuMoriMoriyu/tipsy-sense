const ICON = { Vibrate: "i-vibe", Oscillate: "i-vibe", Constrict: "i-squeeze", Rotate: "i-rotate" };
const NAME = { Vibrate: "Vibrator", Oscillate: "Oscillator", Constrict: "Constrict", Rotate: "Rotate" };
const GAP = 5;
const DRINK = ["", "0 ABV", "1–2 ABV", "3–4 ABV", "5–7 ABV", "8–9 ABV", "10–14 ABV", "15–29 ABV", "30+ ABV", "Vomit"];
const WAVE_ROW = 6;
const SWING = 10;
const MAX_SECONDS = 30;

let state = null;
let selected = null;
let tab = 0;
let shape = "";
let sideKey = "";
let drag = null;
let page = "toy";
let confirming = false;
let feelDrag = null;

const $ = id => document.getElementById(id);
const send = (cmd, extra) => window.chrome.webview.postMessage(Object.assign({ cmd }, extra || {}));
const icon = name => `<svg class="i"><use href="#${name}"/></svg>`;
const esc = s => String(s).replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);
const shortName = n => n.replace(/^Lovense\s+/i, "");
const snap = v => Math.max(0, Math.min(100, Math.round(v / GAP) * GAP));

function motorLabel(toy, i) {
  const m = toy.motors[i];
  const n = toy.motors.slice(0, i + 1).filter(x => x.kind === m.kind).length;
  return `${NAME[m.kind] || m.kind} ${n}`;
}

function currentToy() {
  return state.toys.find(t => t.key === selected) || null;
}

function currentMotor() {
  const t = currentToy();
  return t && t.here ? t.motors[tab] || null : null;
}

function batteryText(t) {
  if (!t.here) return `<em>Away</em>`;
  if (t.battery < 0) return "";
  return `<em class="${t.battery <= 20 ? "low" : ""}">${icon("i-batt")}${t.battery}%</em>`;
}

function renderSide() {
  $("power").classList.toggle("on", state.listening);
  $("feel").classList.toggle("on", page === "feel");
  const key = page + "|" + selected + "|" + state.paused + "|" + state.toys.map(t => t.key + ":" + t.here + ":" + t.battery + ":" + t.on).join("|");
  if (key !== sideKey) {
    sideKey = key;
    $("toys").innerHTML = state.toys.map(t => `
      <li class="toy${t.here ? " connected" : " away"}${t.here && !t.on ? " off" : ""}${page === "toy" && t.key === selected ? " on" : ""}" data-key="${esc(t.key)}"><i></i><span>${esc(t.name)}</span>${batteryText(t)}</li>`).join("");
  }
  renderFind();
}

function renderFind() {
  $("find").classList.toggle("searching", state.searching);
  $("findtext").textContent = state.searching ? "Stop searching" : "Start searching";
  $("findnote").textContent = state.searching ? "Turn your toy on and keep it close" : state.nonew ? "No new toys found" : state.paused ? "Not searching" : "";
}

function renderStatus() {
  const game = { off: "Not running", on: "Running", duel: "In a duel" }[state.game];
  $("game").className = "st" + (state.game === "off" ? "" : " ok");
  $("game").innerHTML = `<i></i>Game: <b>${game}</b>`;
  let now = "Waiting for a drink";
  let cls = "st";
  if (!state.listening) { now = "Stopped, press On to resume"; cls = "st bad"; }
  else if (state.playing) { now = "Playing " + state.playing; cls = "st warn"; }
  $("now").className = cls;
  $("now").innerHTML = `<i></i>Now: <b>${esc(now)}</b>`;
  $("keyhint").textContent = state.hotkey ? "Panic key Ctrl+Alt+P" : "Panic key unavailable (Ctrl+Alt+P is taken)";
}

function emptyView() {
  let title = "No toys yet";
  let text = state.paused ? "Press Start searching, then turn your toy on and keep it close." : "Turn your toy on and keep it close. It shows up here by itself.";
  if (state.engine === "missing") {
    title = "Toy service missing";
    text = "The file intiface-engine.exe next to Tipsy Sense is gone. Reinstall Tipsy Sense.";
  } else if (state.engine === "starting") {
    title = "Starting the toy service";
    text = "This takes a few seconds.";
  }
  return `<div class="empty"><h1>${title}</h1><p>${text}</p>${hintText()}</div>`;
}

function hintText() {
  return state.hint && state.engine === "ok"
    ? `<p class="hint">Still nothing? Close any other app that might be using your toy. Only one app can use a toy at a time.</p>` : "";
}

function awayView(t) {
  return `
    <div class="head">
      <div class="ico">${icon("i-toy")}</div>
      <h1>${esc(shortName(t.name))}</h1>
      <span class="link">${icon("i-bt")}Away</span>
      <div class="right"><button class="btn" id="forget">${icon("i-x")}Forget</button></div>
    </div>
    <div class="empty away">
      <p>${state.paused ? "Press Start searching to find it again." : "Turn it on and keep it close. It reconnects by itself."}</p>
      ${hintText()}
    </div>`;
}

function toyView(t) {
  const m = t.motors[tab];
  return `
    <div class="head">
      <div class="ico">${icon("i-toy")}</div>
      <h1>${esc(shortName(t.name))}</h1>
      <span class="link ok">${icon("i-bt")}Connected</span>
      <div class="right">
        <button class="btn" id="test">${icon("i-play")}Test</button>
        <label class="toggle">On<button class="switch" id="toyon" title="Use this toy"></button></label>
      </div>
    </div>
    <div class="tabs">
      ${t.motors.map((x, i) => `
        <button class="tab${i === tab ? " on" : ""}" data-tab="${i}">
          ${icon(ICON[x.kind] || "i-vibe")}${motorLabel(t, i)}<span class="val" data-val="${i}"></span>
        </button>`).join("")}
    </div>
    <section class="panel" id="output">
      <h2>${icon("i-out")}Output</h2>
      ${m ? `
      <div class="row">
        <span class="name">${icon(ICON[m.kind] || "i-vibe")}${motorLabel(t, tab)}</span>
        <span class="sub" id="motorsub"></span>
        <div class="end"><button class="switch" id="motoron" title="Use this motor"></button></div>
      </div>
      <div class="row">
        <span class="name">${icon("i-range")}Range</span>
        <span class="sub">Lightest and strongest it will go</span>
        <div class="end">
          <div class="range" id="range">
            <div class="track"></div>
            <div class="fill"></div>
            <div class="knob" data-end="min" tabindex="0"></div>
            <div class="knob" data-end="max" tabindex="0"></div>
            <div class="ticks">${[0, 25, 50, 75, 100].map(v => `<span style="left:${v}%">${v}</span>`).join("")}</div>
          </div>
          <span class="readout" id="rangeout"></span>
        </div>
      </div>
      <div class="row">
        <span class="name">${icon("i-level")}Now</span>
        <span class="sub" id="nowsub"></span>
        <div class="end"><div class="meter"><div class="fill" id="meter"></div></div><span class="readout" id="nowout"></span></div>
      </div>` : ""}
    </section>`;
}

function placeRange(min, max) {
  const r = $("range");
  if (!r) return;
  const at = v => `calc(7px + (100% - 14px) * ${v / 100})`;
  const [lo, hi] = r.querySelectorAll(".knob");
  lo.style.left = at(min);
  hi.style.left = at(max);
  const fill = r.querySelector(".fill");
  fill.style.left = at(min);
  fill.style.width = `calc((100% - 14px) * ${(max - min) / 100})`;
  $("rangeout").textContent = `${min}–${max}%`;
}

function feelView() {
  const ask = confirming
    ? `<span class="ask">Reset every row?</span><button class="btn" id="resetno">Cancel</button><button class="btn" id="resetyes">${icon("i-reset")}Reset</button>`
    : `<button class="btn" id="reset">${icon("i-reset")}Reset to default</button>`;
  return `
    <div class="head">
      <div class="ico">${icon("i-feel")}</div>
      <h1>Feel</h1>
      <span class="link">How each drink feels</span>
      <div class="right">${ask}</div>
    </div>
    <p class="lead">Strength is a share of each toy's Range. Changes save by themselves.</p>
    <section class="panel feel">
      <div class="frow fhead"><span>#</span><span>Drink</span><span>Strength</span><span></span><span>Length</span><span></span></div>
      ${state.feel.map(f => f.row === 1 ? `
      <div class="frow fixed"><span class="num">1</span><span class="drink">${DRINK[1]}</span><span class="nothing">Nothing</span><span></span><span class="len">–</span><span></span></div>` : `
      <div class="frow" data-row="${f.row}">
        <span class="num">${f.row}</span>
        <span class="drink">${DRINK[f.row]}${f.row === WAVE_ROW ? "<small>wave</small>" : ""}</span>
        <div class="slider"><div class="track"></div><div class="fill"></div><div class="knob" tabindex="0"></div></div>
        <span class="readout"></span>
        <div class="stepper"><button class="step" data-d="-1">−</button><span class="len"></span><button class="step" data-d="1">+</button></div>
        <button class="btn try">${icon("i-play")}Try</button>
      </div>`).join("")}
    </section>`;
}

function strengthText(row, v) {
  if (v <= 0) return "Off";
  return row === WAVE_ROW ? `${Math.max(5, v - SWING)}–${Math.min(100, v + SWING)}%` : `${v}%`;
}

function feelRow(row) {
  return state.feel.find(f => f.row === row);
}

function placeSlider(el, row, v) {
  const at = `calc(7px + (100% - 14px) * ${v / 100})`;
  el.querySelector(".knob").style.left = at;
  el.querySelector(".fill").style.width = `calc((100% - 14px) * ${v / 100})`;
  const r = el.closest(".frow");
  r.querySelector(".readout").textContent = strengthText(row, v);
  r.querySelector(".try").disabled = v <= 0;
}

function updateFeel() {
  document.querySelectorAll(".frow[data-row]").forEach(r => {
    const row = +r.dataset.row;
    const f = feelRow(row);
    if (!f) return;
    placeSlider(r.querySelector(".slider"), row, feelDrag && feelDrag.row === row ? feelDrag.v : f.strength);
    r.querySelector(".len").textContent = `${f.seconds} s`;
    const [minus, plus] = r.querySelectorAll(".step");
    minus.disabled = f.seconds <= 1;
    plus.disabled = f.seconds >= MAX_SECONDS;
  });
}

function setFeel(row, strength, seconds) {
  const f = feelRow(row);
  if (!f || (f.strength === strength && f.seconds === seconds)) return;
  f.strength = strength;
  f.seconds = seconds;
  send("feel", { row, strength, seconds });
  updateFeel();
}

function renderMain() {
  if (page === "feel") {
    const next = `feel:${confirming}`;
    if (next !== shape) {
      shape = next;
      drag = null;
      $("main").innerHTML = feelView();
    }
    updateFeel();
    return;
  }
  const t = currentToy();
  const next = !t ? `empty:${state.engine}:${state.hint}:${state.paused}`
    : !t.here ? `away:${t.key}:${state.hint}:${state.engine}:${state.paused}`
    : `toy:${t.key}:${t.motors.map(m => m.key).join(",")}:${tab}`;
  if (next !== shape) {
    shape = next;
    drag = null;
    $("main").innerHTML = !t ? emptyView() : t.here ? toyView(t) : awayView(t);
  }
  if (!t || !t.here) return;
  t.motors.forEach((m, i) => {
    const v = document.querySelector(`[data-val="${i}"]`);
    if (v) v.textContent = m.level;
  });
  $("toyon").classList.toggle("on", t.on);
  $("test").disabled = !t.on;
  const m = t.motors[tab];
  if (!m) return;
  $("output").classList.toggle("off", !t.on || !m.on);
  $("motoron").classList.toggle("on", m.on);
  $("motoron").disabled = !t.on;
  $("motorsub").textContent = !t.on ? "Toy is off" : m.on ? "Follows your drinks" : "Off";
  if (!drag) placeRange(m.min, m.max);
  $("meter").style.width = m.level + "%";
  $("nowout").textContent = m.level + "%";
  const playing = state.playing ? state.playing[0].toUpperCase() + state.playing.slice(1) : "Idle";
  $("nowsub").textContent = state.listening ? playing : "Stopped";
}

function render() {
  if (!state) return;
  if (!currentToy()) {
    const first = state.toys.find(x => x.here) || state.toys[0];
    selected = first ? first.key : null;
    tab = 0;
  }
  const t = currentToy();
  if (t && t.here && tab >= t.motors.length) tab = 0;
  renderSide();
  renderStatus();
  renderMain();
}

function setRange(min, max) {
  const t = currentToy();
  const m = currentMotor();
  if (!m) return;
  m.min = min;
  m.max = max;
  placeRange(min, max);
  send("range", { name: t.name, motor: m.key, min, max });
}

function clampEnd(end, v, m) {
  return end === "min" ? Math.min(snap(v), m.max - GAP) : Math.max(snap(v), m.min + GAP);
}

window.chrome.webview.addEventListener("message", e => {
  state = e.data;
  render();
});

document.addEventListener("click", e => {
  const toy = e.target.closest(".toy");
  if (toy) { selected = toy.dataset.key; tab = 0; page = "toy"; render(); return; }
  const tb = e.target.closest(".tab");
  if (tb) { tab = +tb.dataset.tab; render(); return; }
  if (!state) return;
  if (e.target.closest("#feel")) { page = "feel"; confirming = false; render(); return; }
  if (e.target.closest("#reset")) { confirming = true; render(); return; }
  if (e.target.closest("#resetno")) { confirming = false; render(); return; }
  if (e.target.closest("#resetyes")) { confirming = false; send("feelreset"); render(); return; }
  const fr = e.target.closest(".frow[data-row]");
  if (fr) {
    const row = +fr.dataset.row;
    const f = feelRow(row);
    const step = e.target.closest(".step");
    if (step && f) setFeel(row, f.strength, Math.max(1, Math.min(MAX_SECONDS, f.seconds + +step.dataset.d)));
    if (e.target.closest(".try") && f && f.strength > 0) send("try", { row });
    return;
  }
  const t = currentToy();
  if (e.target.closest("#power")) { send(state.listening ? "stop" : "resume"); return; }
  if (e.target.closest("#stop")) { send("stop"); return; }
  if (e.target.closest("#logs")) { send("logs"); return; }
  if (e.target.closest("#test")) { if (t && t.on) send("test", { name: t.name }); return; }
  if (e.target.closest("#toyon")) { t.on = !t.on; send("toy", { name: t.name, on: t.on }); render(); return; }
  if (e.target.closest("#motoron")) {
    const m = currentMotor();
    if (m && t.on) { m.on = !m.on; send("motor", { name: t.name, motor: m.key, on: m.on }); render(); }
    return;
  }
  if (e.target.closest("#forget")) { if (t && !t.here) send("forget", { name: t.name }); return; }
  if (e.target.closest("#find")) {
    send(state.searching ? "stopscan" : "scan");
    state.searching = !state.searching;
    state.paused = !state.searching;
    state.nonew = false;
    render();
  }
});

document.addEventListener("pointerdown", e => {
  const sl = e.target.closest(".frow .slider");
  if (sl) {
    const row = +sl.closest(".frow").dataset.row;
    const f = feelRow(row);
    if (!f) return;
    e.preventDefault();
    sl.querySelector(".knob").focus();
    sl.setPointerCapture(e.pointerId);
    const r = sl.getBoundingClientRect();
    const at = ev => snap(((ev.clientX - r.left - 7) / (r.width - 14)) * 100);
    feelDrag = { row, v: at(e) };
    placeSlider(sl, row, feelDrag.v);
    const move = ev => { feelDrag.v = at(ev); placeSlider(sl, row, feelDrag.v); };
    const up = () => {
      removeEventListener("pointermove", move);
      removeEventListener("pointerup", up);
      const v = feelDrag.v;
      feelDrag = null;
      setFeel(row, v, feelRow(row).seconds);
    };
    addEventListener("pointermove", move);
    addEventListener("pointerup", up);
    return;
  }
  const knob = e.target.closest("#range .knob");
  const m = currentMotor();
  if (!knob || !m) return;
  knob.setPointerCapture(e.pointerId);
  const end = knob.dataset.end;
  const r = $("range").getBoundingClientRect();
  drag = { min: m.min, max: m.max };
  const move = ev => {
    drag[end] = clampEnd(end, ((ev.clientX - r.left - 7) / (r.width - 14)) * 100, { min: drag.min, max: drag.max });
    placeRange(drag.min, drag.max);
  };
  const up = () => {
    removeEventListener("pointermove", move);
    removeEventListener("pointerup", up);
    const d = drag;
    drag = null;
    if (d && (d.min !== m.min || d.max !== m.max)) setRange(d.min, d.max);
  };
  addEventListener("pointermove", move);
  addEventListener("pointerup", up);
});

document.addEventListener("keydown", e => {
  const fk = e.target.closest(".frow .knob");
  if (fk) {
    const step = e.key === "ArrowLeft" || e.key === "ArrowDown" ? -GAP : e.key === "ArrowRight" || e.key === "ArrowUp" ? GAP : 0;
    if (!step) return;
    e.preventDefault();
    const row = +fk.closest(".frow").dataset.row;
    const f = feelRow(row);
    if (f) setFeel(row, snap(f.strength + step), f.seconds);
    return;
  }
  const knob = e.target.closest("#range .knob");
  const m = currentMotor();
  if (!knob || !m) return;
  const step = e.key === "ArrowLeft" || e.key === "ArrowDown" ? -GAP : e.key === "ArrowRight" || e.key === "ArrowUp" ? GAP : 0;
  if (!step) return;
  e.preventDefault();
  const end = knob.dataset.end;
  const v = clampEnd(end, m[end] + step, m);
  if (v !== m[end]) setRange(end === "min" ? v : m.min, end === "max" ? v : m.max);
});
