// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// AllControls?tab=14 at 1366x860: plays the video of the media page (a hidden <video> element, its frames drawn by
// MediaPlayerView), then shows the WebBrowser page (an iframe over the canvas). Screenshots in $WFNT_SHOTS.
const path = require('path');

module.exports = async (page, { lines }) => {
  const out = (name) => path.join(process.env.WFNT_SHOTS ?? '.', name);
  await page.waitForTimeout(800);
  await page.mouse.click(417, 135); // Play video
  await page.waitForTimeout(2500);
  await page.screenshot({ path: out('allcontrols-media-playing.png') });
  const playing = await page.evaluate(() => Array.from(document.querySelectorAll('video')).map((v) => `${v.currentSrc.split('/').pop()} t=${v.currentTime.toFixed(2)} paused=${v.paused}`));
  lines.push(`MEDIA ${playing.join(' | ')}`);
  await page.mouse.click(246, 103); // WebBrowser tab
  await page.waitForTimeout(2000);
  await page.screenshot({ path: out('allcontrols-webbrowser.png') });
  const frames = await page.evaluate(() => Array.from(document.querySelectorAll('iframe')).map((f) => `${f.style.width}x${f.style.height} display=${f.style.display}`));
  lines.push(`IFRAMES ${frames.join(' | ')}`);
};
