// A small driver for Chrome over its own protocol: Node 22 or later, no package. Used by check.mjs and grey/check.mjs.
import { spawn } from 'node:child_process';
import { existsSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const PLACES = [
  process.env.CHROME,
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
  '/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge',
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
  '/usr/bin/google-chrome',
  '/usr/bin/chromium',
];

// Runs inside the page before its own scripts: a pad that the test holds in its hands.
const FAKE_PAD = `
  window.fakePad = { connected: true, mapping: 'standard', id: 'Test pad', index: 0, axes: [0, 0, 0, 0], buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })) };
  window.fakePads = [window.fakePad];
  navigator.getGamepads = () => window.fakePads;
`;

const PROTOTYPE_OPEN = 'window.proto && document.querySelector("#hud").children.length > 0';

export async function launch({ width = 1920, height = 1080, pad = true, flags = [], ready = PROTOTYPE_OPEN } = {}) {
  const chrome = PLACES.find(p => p && existsSync(p));
  if (!chrome) throw new Error('No Chrome or Edge found; set CHROME to its path');
  const profile = mkdtempSync(join(tmpdir(), 'arc-gpad-6431-chrome-'));
  const args = [
    '--headless=new',
    '--remote-debugging-port=0',
    `--user-data-dir=${profile}`,
    '--no-first-run',
    '--hide-scrollbars',
    '--mute-audio',
    `--window-size=${width},${height}`,
    ...flags,
    'about:blank',
  ];
  const child = spawn(chrome, args, { stdio: ['ignore', 'ignore', 'pipe'] });
  // However this process ends, by process.exit, an error or a signal, its browser goes too; only a kill -9 leaves it.
  const end = () => {
    child.kill('SIGKILL');
    try { rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 }); } catch { /* the system clears its temporary folder */ }
  };
  const ends = [['exit', end], ...[['SIGINT', 130], ['SIGTERM', 143], ['SIGHUP', 129]].map(([signal, code]) => [signal, () => process.exit(code)])];
  for (const [event, act] of ends) process.once(event, act);
  const address = await new Promise((done, fail) => {
    let text = '';
    const late = setTimeout(() => fail(new Error('Chrome did not start within 60 s')), 60000);
    child.stderr.on('data', d => {
      text += d;
      const found = text.match(/ws:\/\/\S+/);
      if (found) {
        clearTimeout(late);
        done(found[0]);
      }
    });
  });
  const port = new URL(address).port;
  const target = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find(t => t.type === 'page');
  const socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((done, fail) => {
    socket.onopen = done;
    socket.onerror = fail;
  });

  let serial = 0;
  const waiting = new Map(),
    errors = [],
    requests = [];
  socket.onmessage = e => {
    const m = JSON.parse(e.data);
    if (m.id) {
      const w = waiting.get(m.id);
      waiting.delete(m.id);
      m.error ? w.fail(new Error(m.error.message)) : w.done(m.result);
      return;
    }
    if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text);
    if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') errors.push(m.params.args.map(a => a.value ?? a.description).join(' '));
    if (m.method === 'Network.requestWillBeSent') requests.push(m.params.request.url);
  };
  // A browser that goes away ends every wait with an error.
  socket.onclose = () => {
    for (const w of waiting.values()) w.fail(new Error('the browser has closed the page'));
    waiting.clear();
  };
  const send = (method, params = {}) =>
    new Promise((done, fail) => {
      if (socket.readyState !== 1) return fail(new Error('the browser is gone'));
      const id = ++serial;
      waiting.set(id, { done, fail });
      socket.send(JSON.stringify({ id, method, params }));
    });

  await send('Page.enable');
  await send('Runtime.enable');
  await send('Network.enable');
  if (pad) await send('Page.addScriptToEvaluateOnNewDocument', { source: FAKE_PAD });

  const page = {
    errors,
    requests,
    size: (w, h, touch = false, density = 1) =>
      send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: density, mobile: false }).then(() =>
        send('Emulation.setTouchEmulationEnabled', { enabled: touch }),
      ),
    async open(url) {
      await send('Page.navigate', { url });
      await page.until(ready);
    },
    // Runs code in the page and gives back its value.
    async run(code) {
      const r = await send('Runtime.evaluate', { expression: code, awaitPromise: true, returnByValue: true });
      if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
      return r.result.value;
    },
    async until(code, ms = 8000) {
      const end = Date.now() + ms;
      while (Date.now() < end) {
        // A page that is just going away answers with an error: ask the next one.
        if (await page.run(`!!(${code})`).catch(e => { if (!/navigated or closed|context/i.test(e.message)) throw e; return false; })) return true;
        await page.wait(20);
      }
      throw new Error(`Waited ${ms} ms in vain for: ${code}`);
    },
    wait: ms => new Promise(done => setTimeout(done, ms)),
    // Lets `ms` of the page's own time pass, or as much of it as `code` needs to come true. The first call takes the frames from the browser: from then on they come only here, 60 a second of that time, so the speed of the machine changes nothing.
    async pass(ms, code = 'false') {
      const met = await page.run(`(async () => {
        if (!window.frameSteps) {
          const steps = window.frameSteps = { at: 0, next: [] }, real = requestAnimationFrame.bind(window);
          window.requestAnimationFrame = f => steps.next.push(f);
          await new Promise(done => real(t => { steps.at = t; done(); }));
        }
        const steps = window.frameSteps, end = proto.now + ${ms}, met = () => !!(${code});
        for (let left = ${Math.ceil(ms * 0.06) + 60}; !met() && proto.now < end; left--) { if (!steps.next.length || !left) throw new Error('the page ' + (left ? 'asks for no more frames' : 'has frames, but its time stands still')); steps.at += 1000 / 60; for (const f of steps.next.splice(0)) f(steps.at); await 0; }
        return met();
      })()`);
      if (!met && code !== 'false') throw new Error(`In ${ms} ms of the page's time never true: ${code}`);
    },
    key: (type, code) => send('Input.dispatchKeyEvent', { type, code, key: code, windowsVirtualKeyCode: 0 }),
    mouse: (x, y, type = 'mouseMoved') => send('Input.dispatchMouseEvent', { type, x, y, button: type === 'mouseMoved' ? 'none' : 'left', clickCount: 1 }),
    async touch(x, y) {
      await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] });
      await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    },
    async picture(file) {
      const { data } = await send('Page.captureScreenshot', { format: 'png' });
      writeFileSync(file, Buffer.from(data, 'base64'));
    },
    async close() {
      const gone = new Promise(done => child.once('exit', done));
      await send('Browser.close').catch(() => {});
      await Promise.race([gone, page.wait(5000)]);
      if (child.exitCode === null) child.kill();
      rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
      for (const [event, act] of ends) process.off(event, act);
    },
  };
  await page.size(width, height);
  return page;
}
