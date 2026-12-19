// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The scenario of tests/Packaging/run.sh for tools/browser/run.js: clicks the button of the test form (the main form is
// the page, the button at 24,24 of its client area) and waits for the click to reach the application.
module.exports = async (page, { waitFor }) => {
  await page.mouse.click(100, 44);
  await waitFor('WFNT-CLICK', 30000);
};
