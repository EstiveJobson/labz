import { readFileSync } from 'node:fs';
import { chromium } from 'playwright';

const statePath = process.argv[2];
const state = JSON.parse(readFileSync(statePath, 'utf8'));
const browser = await chromium.launch({ headless: true });
const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });

await page.addInitScript(() => {
  window.chrome = {
    webview: {
      postMessage() {},
      addEventListener() {},
    },
  };
});

await page.goto('http://127.0.0.1:4173/', { waitUntil: 'networkidle' });
await page.waitForSelector('.react-flow');
await page.evaluate((message) => {
  window.__labzOnMessage(message);
}, state);
await page.waitForFunction(() => document.querySelectorAll('.react-flow__node').length >= 500);

await page.getByRole('button', { name: 'Diagnóstico' }).click();
await page.getByRole('button', { name: 'Mostrar quadros por segundo' }).click();

const pane = page.locator('.react-flow__pane');
const box = await pane.boundingBox();
if (!box) {
  throw new Error('The canvas pane has no box.');
}

const pan = await sample(page, () => sweep(page, box, 6, { x: box.x + 80, y: box.y + 80 }, { x: 12, y: 0 }));
const zoom = await sample(page, async () => {
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.keyboard.down('Control');
  const start = Date.now();
  let zoomIn = true;
  while (Date.now() - start < 6000) {
    await page.mouse.wheel(0, zoomIn ? -160 : 160);
    zoomIn = !zoomIn;
    await page.waitForTimeout(40);
  }
  await page.keyboard.up('Control');
});

const node = page.locator('.react-flow__node').first();
const nodeBox = await node.boundingBox();
if (!nodeBox) {
  throw new Error('No component node to drag.');
}
const drag = await sample(page, () =>
  sweep(page, box, 6, { x: nodeBox.x + nodeBox.width / 2, y: nodeBox.y + 12 }, { x: 8, y: 3 }),
);

console.log(JSON.stringify({ pan, zoom, drag }, null, 2));
await browser.close();

async function sample(current, action) {
  const before = await current.locator('.fps-overlay').innerText().catch(() => '');
  await action();
  await current.waitForFunction(
    (previous) => {
      const overlay = document.querySelector('.fps-overlay');
      return overlay !== null && overlay.textContent !== previous && overlay.textContent !== '';
    },
    before,
    { timeout: 12000 },
  );
  const overlay = current.locator('.fps-overlay');
  return {
    avg: Number(await overlay.getAttribute('data-fps-avg')),
    p5: Number(await overlay.getAttribute('data-fps-p5')),
    atLeast30: Number(await overlay.getAttribute('data-fps-at-least-30')),
    worstMs: Number(await overlay.getAttribute('data-fps-worst-ms')),
    text: await overlay.innerText(),
  };
}

async function sweep(current, area, seconds, origin, step) {
  let x = origin.x;
  let y = origin.y;
  await current.mouse.move(x, y);
  await current.mouse.down();
  const start = Date.now();
  while (Date.now() - start < seconds * 1000) {
    x += step.x;
    y += step.y;
    if (x > area.x + area.width - 24) {
      x = area.x + 40;
    }
    if (y > area.y + area.height - 24) {
      y = area.y + 40;
    }
    await current.mouse.move(x, y);
    await current.waitForTimeout(16);
  }
  await current.mouse.up();
}
