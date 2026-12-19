// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The Gallery smoke scenario (tools/browser/smoke.sh): real DOM input through Playwright on the main form of
// samples/Gallery.Browser, which is the page (page mode: no caption, the client area is the viewport), at 1280x800. Clicks a tile, types into the text box, opens a menu, opens the About
// message box (await MessageBox.ShowAsync: it works with JSPI and without it, run.js --no-jspi), closes it with Enter.
// Screenshots go next to the --shot file.
const path = require('path');

module.exports = async (page, { lines, shot }) => {
  const out = (name) => path.join(process.env.WFNT_SHOTS ?? '.', name);
  const settle = () => page.waitForTimeout(400);
  const step = (text) => lines.push(`STEP ${text}`);

  // A tile: the status bar says which one.
  await page.mouse.click(88, 202);
  await settle();
  step('clicked panel 1');

  // The text box: select all and type (keys through the hidden textarea, characters through its input events).
  await page.mouse.click(776, 271);
  await page.keyboard.press('Control+A');
  await page.keyboard.type('Hello from WebAssembly');
  await settle();
  await shot(out('gallery-typed.png'));
  step('typed');

  // The File menu (a popup canvas above the form).
  await page.mouse.click(24, 13);
  await settle();
  await shot(out('gallery-menu.png'));
  step('menu open');
  await page.keyboard.press('Escape');
  await page.keyboard.press('Escape');
  await settle();

  // Help > About: the message box is modal (MessageBox.ShowAsync) while the page stays live.
  await page.mouse.click(117, 13);
  await settle();
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await page.waitForTimeout(800);
  await shot(out('gallery-messagebox.png'));
  step('message box open');
  // The page still answers while the message box is open: evaluate some script.
  const alive = await page.evaluate(() => document.querySelectorAll('canvas').length);
  step(`canvases while the message box is open: ${alive}`);
  await page.keyboard.press('Enter');
  await settle();
  await shot(out('gallery-after.png'));
  step('message box closed');
};
