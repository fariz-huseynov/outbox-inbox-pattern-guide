<script setup lang="ts">
// Self-playing walkthrough for the home page: an order is saved with its outbox row in one transaction,
// the publisher sends it to RabbitMQ, the worker records it in its inbox, and a duplicate is skipped.
// Pauses when off screen or in a hidden tab; shows one still frame for reduced motion.
// @ts-nocheck
import { onBeforeUnmount, onMounted, ref } from 'vue'

const root = ref<HTMLElement | null>(null)
let stopAll = () => {}

onMounted(() => {
let ro: ResizeObserver | undefined, io: IntersectionObserver | undefined

const $ = id => root.value!.querySelector('#sc-' + id) as any;
const NS = 'http://www.w3.org/2000/svg';
const stage = $('stage'), vp = $('vp');
function fit() { const s = vp.clientWidth / 1000; stage.style.transform = `scale(${s})`; vp.style.height = (466 * s) + 'px'; }
ro = new ResizeObserver(fit); ro.observe(vp); fit();
const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;

// Time only runs while the band is on screen and the tab is visible.
let visible = false, gen = 0;
class Stop extends Error {}
const running = () => visible && !document.hidden;
function sleep(ms) {
  const my = gen;
  return new Promise((res, rej) => {
    let left = ms;
    const t = setInterval(() => {
      if (my !== gen) { clearInterval(t); rej(new Stop()); return; }
      if (running()) { left -= 40; if (left <= 0) { clearInterval(t); res(); } }
    }, 40);
  });
}

const COLORS = { plain: '#eaf2ff', event: '#9b87ff', ok: '#5fe0a0', dup: '#ffc45c' };
const TRAIL = { plain: 'white', event: 'violet', ok: 'green', dup: 'amber' };
const ICON = { event: '✉', ok: '✓', dup: '✉' };
function el(tag: string, attrs: Record<string, any>, text?: string) { const e = document.createElementNS(NS, tag); for (const k in attrs) e.setAttribute(k, attrs[k]); if (text) e.textContent = text; return e; }
function drawPacket(kind, label) {
  const g = $('pk'); g.innerHTML = '';
  const plain = kind === 'plain', c = COLORS[kind];
  const w = label.length * 7.4 + (plain ? 24 : 40);
  g.appendChild(el('rect', { x: -w / 2, y: -14, width: w, height: 28, rx: kind === 'event' || kind === 'dup' ? 6 : 14, fill: plain ? '#0a2c55' : c, stroke: c, 'stroke-width': 2, class: 'glow', style: `color:${c}` }));
  if (!plain) g.appendChild(el('text', { x: -w / 2 + 12, y: 4.5, fill: '#08203f', 'font-size': 13 }, ICON[kind]));
  g.appendChild(el('text', { x: plain ? 0 : 9, y: 4.5, 'text-anchor': 'middle', fill: plain ? '#eaf2ff' : '#08203f' }, label));
}
// Move a message along a route, drawing a glowing trail behind it.
async function send(route, kind, label, back = false) {
  const path = $(route), len = path.getTotalLength();
  const trail = el('path', { d: path.getAttribute('d'), class: 'trail ' + TRAIL[kind] });
  trail.style.strokeDasharray = len; trail.style.strokeDashoffset = back ? -len : len;
  $('trails').appendChild(trail);
  drawPacket(kind, label);
  const g = $('pk'); g.setAttribute('opacity', 1);
  const dur = Math.max(1100, len * 3.2), my = gen;
  await new Promise((res, rej) => {
    let acc = 0, last = null;
    const frame = now => {
      if (my !== gen) { rej(new Stop()); return; }
      if (last !== null && running()) acc += now - last;
      last = now;
      const p = Math.min(1, acc / dur), e = p < .5 ? 2 * p * p : 1 - Math.pow(-2 * p + 2, 2) / 2;
      const at = path.getPointAtLength((back ? 1 - e : e) * len);
      g.setAttribute('transform', `translate(${at.x} ${at.y})`);
      trail.style.strokeDashoffset = (back ? -1 : 1) * len * (1 - e);
      if (p < 1) requestAnimationFrame(frame); else res();
    };
    requestAnimationFrame(frame);
  });
  g.setAttribute('opacity', 0);
  setTimeout(() => { trail.style.opacity = 0; setTimeout(() => trail.remove(), 900); }, 400);
}
async function stamps(where, list) {
  const s = $('stamps'); s.innerHTML = ''; s.style.left = where.left + 'px'; s.style.top = where.top + 'px';
  for (const t of list) { const d = document.createElement('span'); d.className = 'stamp' + (t.startsWith('duplicate') ? ' warn' : ''); d.textContent = t; s.appendChild(d); void d.offsetWidth; d.classList.add('show'); await sleep(420); }
}
function glow(id, on) { $(id).classList.toggle('on', on); }
function row(table, html, cls = '') { const d = document.createElement('div'); d.className = 'r new ' + cls; d.innerHTML = html; $(table).appendChild(d); setTimeout(() => d.classList.remove('new'), 1600); return d; }
async function tline(cls, text, ms = 26) { const d = document.createElement('div'); d.className = cls; $('tbody').appendChild(d); for (const ch of text) { d.textContent += ch; await sleep(ms); } }
function queue(n) { $('qdots').innerHTML = '<i></i>'.repeat(n); }

const ORDER = '01a2…f2a7', MSG = '01a2…c9d1';
let outboxRow = null;

let idx = 0;
function chapter(name, steps) { $('chapter').textContent = name; idx = 0; $('prog').innerHTML = '<i></i>'.repeat(steps); }
async function say(html) {
  idx++;
  [...$('prog').children].forEach((d, i) => { d.classList.toggle('on', i < idx - 1); d.classList.toggle('now', i === idx - 1); });
  const ln = $('line'); ln.style.opacity = 0; await sleep(200); ln.innerHTML = html; ln.style.opacity = 1;
}

function reset() {
  $('tbody').innerHTML = ''; $('stamps').innerHTML = '';
  $('rows-orders').innerHTML = ''; $('rows-outbox').innerHTML = ''; $('rows-inbox').innerHTML = '';
  $('ship-n').textContent = '0'; queue(0); outboxRow = null;
  ['tx', 'pub', 'ex', 'q', 'wk', 'ship'].forEach(id => glow(id, false));
}
async function placeOrder() {
  chapter('Place an order', 4); reset();
  await say('Alex places an order. The API must save it <em>and</em> tell Shipping about it.');
  await tline('p', '$ curl -X POST \\');
  await tline('p', '    localhost:5080/orders \\');
  await tline('d', '  -d \'{"customerEmail":', 12);
  await tline('d', '      "alex@contoso.com",', 12);
  await tline('d', '      "items":[{"sku":"BOOK-1",', 12);
  await tline('d', '        "quantity":2}]}\'', 12);
  await send('rt-post', 'plain', 'POST /orders');
  await say('The order and an <em>OrderPlaced</em> outbox row are saved in <em>one transaction</em>.');
  glow('tx', true); await sleep(300);
  row('rows-orders', `<b>${ORDER}</b><span>alex@contoso.com</span>`); await sleep(450);
  outboxRow = row('rows-outbox', `<b>${MSG}</b><span class="pill wait">pending</span>`); await sleep(300);
  await stamps({ left: 364, top: 428 }, ['order ✓', 'outbox row ✓', 'one commit ✓']);
  glow('tx', false);
  await say('Both rows exist, or neither does. The API answers right away; RabbitMQ is not involved yet.');
  await send('rt-post', 'ok', '201 Created', true);
  await tline('w', 'HTTP/1.1 201 Created', 20); $('stamps').innerHTML = '';
  await say('Nothing has been sent yet. The event waits safely in the outbox table.');
  await sleep(1800);
}
async function publish() {
  chapter('Publish', 3);
  await say('Every second the <em>OutboxPublisher</em> looks for pending rows.');
  glow('pub', true); await sleep(900);
  await say('It publishes the row to the <em>orders</em> exchange, with the row id as the message id.');
  glow('ex', true); await send('rt-pub', 'event', `OrderPlaced · ${MSG}`);
  await send('rt-route', 'event', 'route'); glow('ex', false); glow('q', true); queue(1); await sleep(300);
  await say('Only after the broker\'s <em>confirm</em> does the row become sent. A crash before that means it is sent again.');
  await send('rt-pub', 'ok', 'confirm', true);
  outboxRow.querySelector('.pill').className = 'pill sent'; outboxRow.querySelector('.pill').textContent = 'sent';
  glow('pub', false); await stamps({ left: 364, top: 428 }, ['broker confirm ✓', 'processed_at set']);
  await sleep(1600); $('stamps').innerHTML = '';
}
async function consume() {
  chapter('Consume', 3);
  await say('The queue delivers the message to the <em>Shipping worker</em>.');
  queue(0); glow('q', false); glow('wk', true); await send('rt-deliver', 'event', `id ${MSG}`);
  await say('Its <em>inbox</em> has never seen this id. Inbox row and shipment are saved in one transaction.');
  row('rows-inbox', `<b>${MSG}</b><span>handled</span>`); await sleep(400);
  glow('ship', true); $('ship-n').textContent = '1'; await sleep(300);
  await stamps({ left: 684, top: 428 }, ['new id ✓', 'shipment ✓', 'ack ✓']);
  await say('Then it acknowledges the message, so the broker can forget it.');
  glow('ship', false); glow('wk', false); await sleep(1600); $('stamps').innerHTML = '';
}
async function duplicate() {
  chapter('A duplicate', 3);
  await say('The same message arrives again, say after a lost ack. Delivery is <em>at least once</em>.');
  glow('q', true); queue(1); await sleep(500); queue(0); glow('q', false);
  glow('wk', true); await send('rt-deliver', 'dup', `id ${MSG} again`);
  await say('The inbox already has this id, so the worker <em>skips</em> it and acks.');
  $('rows-inbox').firstElementChild?.classList.add('hit'); await sleep(400);
  await stamps({ left: 684, top: 428 }, ['duplicate skipped', 'ack ✓']);
  await say('Still one shipment. The order\'s effect happened <em>exactly once</em>.');
  glow('ship', true); await sleep(2600); glow('ship', false); glow('wk', false);
  $('rows-inbox').firstElementChild?.classList.remove('hit');
  await sleep(1400);
}
async function loop() {
  const my = ++gen;
  try { while (my === gen) { await placeOrder(); await publish(); await consume(); await duplicate(); } }
  catch (e) { if (!(e instanceof Stop)) throw e; }
}

reset(); chapter('Place an order', 4); $('line').innerHTML = 'Alex places an order. The API must save it <em>and</em> tell Shipping about it.';
if (reduce) {
  // Reduced motion: one still frame that tells the main idea.
  $('tbody').innerHTML = '<div class="p">$ curl -X POST \\</div><div class="p">    localhost:5080/orders</div><div class="w">HTTP/1.1 201 Created</div>';
  $('rows-orders').innerHTML = `<div class="r"><b>${ORDER}</b><span>alex@contoso.com</span></div>`;
  $('rows-outbox').innerHTML = `<div class="r"><b>${MSG}</b><span class="pill sent">sent</span></div>`;
  $('rows-inbox').innerHTML = `<div class="r"><b>${MSG}</b><span>handled</span></div>`;
  $('ship-n').textContent = '1';
  $('chapter').textContent = 'In short'; $('prog').innerHTML = '';
  $('line').innerHTML = 'The order and its event are saved in <em>one transaction</em>, published from the outbox, and the worker\'s <em>inbox</em> makes sure a duplicate is handled once.';
} else {
  io = new IntersectionObserver(es => { visible = es.some(e => e.isIntersecting); }, { threshold: 0.25 }); io.observe(vp);
  loop();
}

stopAll = () => { gen++; ro?.disconnect(); io?.disconnect() }
})
onBeforeUnmount(() => stopAll())
</script>

<template>
  <div ref="root" class="scene">
    <div class="viewport" id="sc-vp">
      <div class="stage" id="sc-stage">
        <div class="label" style="left:20px;top:46px">your terminal</div>

        <div class="win term" id="sc-term">
          <div class="bbar"><span class="d"></span><span class="d"></span><span class="d"></span><span class="ttl">zsh — orders</span></div>
          <div class="tbody" id="sc-tbody"></div>
        </div>

        <div class="svc api" id="sc-api">
          <div class="roof">Orders.Api</div>
          <div class="sub">ASP.NET Core · PostgreSQL</div>
          <div class="tx" id="sc-tx">
            <div class="txlabel">one transaction</div>
            <div class="tbl t-orders"><div class="th">orders</div><div class="rows" id="sc-rows-orders"></div></div>
            <div class="tbl t-outbox"><div class="th">outbox_messages</div><div class="rows" id="sc-rows-outbox"></div></div>
          </div>
          <div class="chip pub" id="sc-pub">
            <div class="ct">OutboxPublisher</div>
            <div class="cs">background service · every 1 s</div>
          </div>
        </div>

        <div class="svc mq" id="sc-mq">
          <div class="roof">RabbitMQ</div>
          <div class="box ex" id="sc-ex"><small>exchange</small>orders</div>
          <div class="box q" id="sc-q"><small>queue</small>shipping.order-placed<div class="qdots" id="sc-qdots"></div></div>
        </div>

        <div class="svc wk" id="sc-wk">
          <div class="roof">Shipping.Worker</div>
          <div class="sub">its own database</div>
          <div class="tbl t-inbox"><div class="th">inbox_messages</div><div class="rows" id="sc-rows-inbox"></div></div>
          <div class="ship" id="sc-ship"><small>shipments</small><b id="sc-ship-n">0</b></div>
        </div>

        <div class="stamps" id="sc-stamps"></div>

        <svg class="fx" viewBox="0 0 1000 466" aria-hidden="true">
          <path id="sc-rt-post" class="route" d="M290 152 C 322 152, 330 140, 380 140"/>
          <path id="sc-rt-pub" class="route" d="M640 330 C 668 330, 652 126, 684 126"/>
          <path id="sc-rt-route" class="route" d="M806 126 C 812 126, 818 126, 828 126"/>
          <path id="sc-rt-deliver" class="route" d="M920 182 C 920 204, 920 222, 920 252"/>
          <g id="sc-trails"></g>
          <g id="sc-pk" class="pk" opacity="0"></g>
        </svg>
      </div>
    </div>

    <div class="subtitle" aria-live="polite">
      <span class="chapter" id="sc-chapter">Place an order</span>
      <p class="line" id="sc-line"></p>
    </div>
    <div class="prog" id="sc-prog" aria-hidden="true"></div>
  </div>
</template>

<style>
.scene {
  --bp: #0f3b6e; --ink: #eaf2ff; --ink-soft: #a9c6ea; --line: rgba(143,194,255,.16); --line-major: rgba(143,194,255,.3);
  --violet: #9b87ff; --blue: #5fb0ff; --green: #5fe0a0; --amber: #ffc45c;
  --display: 'Archivo', 'IBM Plex Sans', system-ui, sans-serif;
  --body: 'IBM Plex Sans', system-ui, -apple-system, 'Segoe UI', sans-serif;
  --mono: 'IBM Plex Mono', ui-monospace, Menlo, monospace;
  color: var(--ink);
}
.scene *, .scene *::before, .scene *::after { box-sizing: border-box; }
.scene p { margin: 0; }

.scene .viewport {position: relative; width: 100%;}
.scene .stage {position: absolute; left: 0; top: 0; width: 1000px; height: 466px; transform-origin: 0 0;}
.scene .fx {position: absolute; inset: 0; overflow: visible;}
.scene .route {fill: none; stroke: var(--line-major); stroke-width: 2; stroke-dasharray: 2 7; stroke-linecap: round;}
.scene .trail {fill: none; stroke-width: 3; stroke-linecap: round; transition: opacity .8s;}
.scene .trail.violet {stroke: var(--violet);}
.scene .trail.green {stroke: var(--green);}
.scene .trail.amber {stroke: var(--amber);}
.scene .trail.white {stroke: var(--ink);}
.scene .glow {filter: drop-shadow(0 0 6px currentColor);}
.scene .pk text {font: 600 12px var(--mono);}
.scene .label {position: absolute; font: 500 12px var(--mono); color: var(--ink-soft);}

.scene .win {position: absolute; left: 20px; top: 70px; width: 270px; height: 236px; border-radius: 12px; overflow: hidden; box-shadow: 0 30px 60px -20px rgba(0, 10, 30, .7);}
.scene .bbar {height: 30px; display: flex; align-items: center; gap: 6px; padding: 0 10px;}
.scene .bbar .d {width: 9px; height: 9px; border-radius: 50%;}
.scene .term {background: #071a33; color: #cfe0f5; font: 11.5px/1.65 var(--mono);}
.scene .term .bbar {background: #0f2a50;}
.scene .term .bbar .d {background: #2c4d7a;}
.scene .term .ttl {color: #8fb3db; font-size: 11.5px; margin-left: 8px;}
.scene .tbody {padding: 10px 12px; white-space: pre-wrap; word-break: break-all;}
.scene .tbody .p {color: #7fd1a6;}
.scene .tbody .d {color: #8fb3db;}
.scene .tbody .w {color: #fff; margin-top: 6px;}

.scene .svc {position: absolute; border: 2px solid var(--ink-soft); border-radius: 14px; background: rgba(10, 44, 85, .7); transition: box-shadow .3s, border-color .3s;}
.scene .svc .roof {position: absolute; left: 14px; top: 10px; font: 700 16px var(--display); font-stretch: 112%;}
.scene .svc .sub {position: absolute; left: 14px; top: 33px; font: 11.5px var(--mono); color: var(--ink-soft);}
.scene .api {left: 350px; top: 40px; width: 290px; height: 380px;}
.scene .mq {left: 670px; top: 40px; width: 310px; height: 150px; border-color: #ff9d6b;}
.scene .wk {left: 670px; top: 230px; width: 310px; height: 190px;}
.scene .wk.on {box-shadow: 0 0 28px rgba(95, 224, 160, .35); border-color: var(--green);}

.scene .tx {position: absolute; left: 14px; top: 62px; width: 258px; height: 200px; border: 1.5px dashed var(--ink-soft); border-radius: 10px; transition: border-color .3s, background-color .3s, box-shadow .3s;}
.scene .tx.on {border-color: var(--amber); background: rgba(255, 196, 92, .07); box-shadow: 0 0 22px rgba(255, 196, 92, .3);}
.scene .txlabel {position: absolute; left: 10px; top: 6px; font: 600 11px var(--mono); color: var(--amber);}
.scene .tbl {position: absolute; border: 1.5px solid var(--line-major); border-radius: 8px; background: rgba(7, 26, 51, .75); overflow: hidden;}
.scene .tbl .th {font: 600 11px var(--mono); color: var(--ink-soft); padding: 4px 8px; border-bottom: 1px solid var(--line-major);}
.scene .tbl .rows {padding: 3px 0;}
.scene .tbl .r {display: flex; justify-content: space-between; align-items: center; gap: 6px; font: 11px/1.2 var(--mono); padding: 4px 8px; transition: background-color 1s;}
.scene .tbl .r b {font-weight: 600; color: var(--ink);}
.scene .tbl .r span {color: var(--ink-soft); white-space: nowrap; overflow: hidden; text-overflow: ellipsis;}
.scene .tbl .r.new {background: rgba(255, 196, 92, .22);}
.scene .tbl .r.hit {background: rgba(255, 196, 92, .3);}
.scene .t-orders {left: 10px; top: 26px; width: 234px; height: 74px;}
.scene .t-outbox {left: 10px; top: 112px; width: 234px; height: 74px;}
.scene .t-inbox {left: 14px; top: 62px; width: 180px; height: 96px;}
.scene .pill {font: 600 10px var(--mono); padding: 1px 7px; border-radius: 999px;}
.scene .pill.wait {color: #08203f !important; background: var(--amber);}
.scene .pill.sent {color: #08203f !important; background: var(--green);}

.scene .chip {position: absolute; border: 2px solid var(--violet); border-radius: 10px; background: rgba(10, 44, 85, .9); padding: 9px 12px; transition: background-color .3s, box-shadow .3s;}
.scene .chip.on {background: rgba(155, 135, 255, .18); box-shadow: 0 0 22px rgba(155, 135, 255, .45);}
.scene .pub {left: 14px; top: 278px; width: 258px; height: 82px;}
.scene .chip .ct {font: 600 13px var(--mono); color: var(--violet);}
.scene .chip .cs {font: 11px var(--body); color: var(--ink-soft); margin-top: 4px;}

.scene .box {position: absolute; top: 40px; height: 96px; border: 2px solid; border-radius: 10px; background: rgba(10, 44, 85, .9); padding: 8px 10px; font: 600 12px/1.3 var(--mono); transition: background-color .3s, box-shadow .3s;}
.scene .box small {display: block; font: 400 10.5px var(--body); color: var(--ink-soft); margin-bottom: 3px;}
.scene .ex {left: 14px; width: 120px; border-color: #ff9d6b; color: #ff9d6b;}
.scene .q {left: 158px; width: 138px; border-color: var(--violet); color: var(--violet); word-break: break-all;}
.scene .box.on {background: rgba(255, 157, 107, .14); box-shadow: 0 0 22px rgba(255, 157, 107, .4);}
.scene .q.on {background: rgba(155, 135, 255, .16); box-shadow: 0 0 22px rgba(155, 135, 255, .45);}
.scene .qdots {display: flex; gap: 4px; margin-top: 6px; height: 12px;}
.scene .qdots i {width: 12px; height: 12px; border-radius: 3px; background: var(--violet); box-shadow: 0 0 8px var(--violet);}

.scene .ship {position: absolute; left: 206px; top: 62px; width: 90px; height: 96px; border: 1.5px dashed var(--ink-soft); border-radius: 10px; display: grid; place-items: center; align-content: center; gap: 2px; transition: border-color .3s, color .3s;}
.scene .ship small {font: 11px var(--mono); color: var(--ink-soft);}
.scene .ship b {font: 700 34px var(--display); color: var(--ink);}
.scene .ship.on {border-color: var(--green);}
.scene .ship.on b {color: var(--green);}

.scene .stamps {position: absolute; left: 364px; top: 428px; width: 300px; display: flex; flex-wrap: wrap; gap: 6px;}
.scene .stamp {font: 600 11.5px var(--mono); padding: 3px 9px; border-radius: 6px; border: 1.5px solid var(--green); color: var(--green); background: rgba(95, 224, 160, .1); opacity: 0; transform: scale(1.4) rotate(-4deg); transition: opacity .2s, transform .25s cubic-bezier(.2, 1.6, .4, 1);}
.scene .stamp.warn {border-color: var(--amber); color: var(--amber); background: rgba(255, 196, 92, .1);}
.scene .stamp.show {opacity: 1; transform: none;}

.scene .subtitle {display: flex; align-items: center; gap: 14px; margin-top: 18px; min-height: 52px;}
.scene .chapter {flex: none; font: 600 12px var(--mono); color: #08203f; background: var(--amber); border-radius: 6px; padding: 4px 10px;}
.scene .line {margin: 0; font: 500 clamp(15px, 1.7vw, 19px)/1.4 var(--body); color: var(--ink); text-wrap: balance; transition: opacity .3s;}
.scene .line em {font-style: normal; color: var(--amber);}
.scene .prog {display: flex; gap: 4px; margin-top: 14px;}
.scene .prog i {flex: 1; height: 3px; border-radius: 2px; background: var(--line-major); transition: background-color .4s;}
.scene .prog i.on {background: var(--ink-soft);}
.scene .prog i.now {background: var(--amber);}
@media (max-width: 640px) {
  .scene .subtitle {flex-direction: column; align-items: flex-start; gap: 8px;}
}
@media (prefers-reduced-motion: reduce) {
  .scene .stamp, .scene .tx, .scene .chip, .scene .box, .scene .svc, .scene .trail, .scene .line, .scene .tbl .r {transition: none !important;}
}
</style>
