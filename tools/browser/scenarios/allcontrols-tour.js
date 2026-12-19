// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// AllControls?tour: the page shows every tab in turn (one every 1.5 s) and prints "WFNT-TAB <index> <slug>"; this takes
// a screenshot of each into $WFNT_SHOTS/allcontrols-<index>-<slug>.png.
const path = require('path');

module.exports = async (page, { lines, waitFor }) => {
  const dir = process.env.WFNT_SHOTS ?? '.';
  for (let i = 0; ; i++) {
    const line = await Promise.race([waitFor(`WFNT-TAB ${i} `, 30000).catch(() => null), waitFor('WFNT-TOUR-DONE', 30000).then(() => null, () => null)]);
    if (!line) {
      break;
    }

    const slug = line.split(' ')[2];
    await page.waitForTimeout(700);
    await page.screenshot({ path: path.join(dir, `allcontrols-${String(i).padStart(2, '0')}-${slug}.png`) });
    lines.push(`SHOT ${i} ${slug}`);
  }
};
