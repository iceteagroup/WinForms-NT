// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// A live change of devicePixelRatio (browser zoom, another monitor), emulated through the DevTools protocol: the
// windows' back buffers follow (canvas pixels = CSS size x ratio), and the browser window's resize re-lays out the
// main form, which is the page (page mode). Prints CHECK lines.
module.exports = async (page, { lines, shot }) => {
  const check = (ok, text) => {
    lines.push(`CHECK ${ok ? 'ok' : 'FAILED'} ${text}`);
    if (!ok) {
      throw new Error(text);
    }
  };
  const main = () => page.evaluate(() => {
    const c = Array.from(document.querySelectorAll('canvas')).sort((a, b) => b.width * b.height - a.width * a.height)[0];
    return { w: c.width, h: c.height, cssW: c.getBoundingClientRect().width, ratio: devicePixelRatio };
  });
  const before = await main();
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('Emulation.setDeviceMetricsOverride', { width: 1280, height: 800, deviceScaleFactor: 2, mobile: false });
  await page.waitForTimeout(1500);
  const after = await main();
  check(after.ratio === 2 && Math.abs(after.w - after.cssW * 2) <= 2, `scale 1 -> 2: canvas ${before.w}x${before.h} -> ${after.w}x${after.h}`);
  await cdp.send('Emulation.setDeviceMetricsOverride', { width: 1000, height: 640, deviceScaleFactor: 2, mobile: false });
  await page.waitForTimeout(1500);
  const resized = await main();
  check(Math.abs(resized.cssW - 1000) <= 1, `page resized to 1000 wide: the main form (the page) is ${resized.cssW} CSS pixels wide`);
  if (process.env.WFNT_SHOTS) {
    await shot(require('path').join(process.env.WFNT_SHOTS, 'gallery-dpr2.png'));
  }
};
