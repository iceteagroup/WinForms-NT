// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Input and output of samples/Gallery.Browser (maximized at 1280x800): clipboard both ways (the asynchronous
// Clipboard API and the paste event), files dropped from the desktop (HTML5 drag and drop), OpenFileDialog through the
// browser's file chooser and SaveFileDialog through a download. Prints CHECK lines; a failed check fails the run.
const path = require('path');

module.exports = async (page, { lines, waitFor, shot }) => {
  const out = (name) => path.join(process.env.WFNT_SHOTS ?? '.', name);
  const check = (ok, text) => {
    lines.push(`CHECK ${ok ? 'ok' : 'FAILED'} ${text}`);
    if (!ok) {
      throw new Error(text);
    }
  };

  // Copy: select the text box's text and Ctrl+C; WinForms writes it with navigator.clipboard.writeText.
  await page.mouse.click(776, 271);
  await page.keyboard.press('Control+A');
  await page.keyboard.type('copy me');
  await page.keyboard.press('Control+A');
  await page.keyboard.press('Control+C');
  await page.waitForTimeout(400);
  const copied = await page.evaluate(() => navigator.clipboard.readText());
  check(copied === 'copy me', `copy to the system clipboard ("${copied}")`);

  // Paste: text from another application; the paste event updates the clipboard before Ctrl+V reaches the text box.
  await page.evaluate(() => navigator.clipboard.writeText(' and pasted'));
  await page.keyboard.press('End');
  await page.keyboard.press('Control+V');
  await page.waitForTimeout(400);
  await page.keyboard.press('Control+A');
  await page.keyboard.press('Control+C');
  await page.waitForTimeout(400);
  const pasted = await page.evaluate(() => navigator.clipboard.readText());
  check(pasted === 'copy me and pasted', `paste from the system clipboard ("${pasted}")`);
  await shot(out('gallery-clipboard.png'));

  // A file dropped on the form: DragEnter/DragDrop with FileDrop paths in the in-memory file system.
  await page.evaluate(() => {
    const data = new DataTransfer();
    data.items.add(new File(['dropped content'], 'notes.txt', { type: 'text/plain' }));
    const target = document.elementFromPoint(640, 600);
    for (const type of ['dragenter', 'dragover', 'drop']) {
      target.dispatchEvent(new DragEvent(type, { bubbles: true, cancelable: true, clientX: 640, clientY: 600, dataTransfer: data }));
    }
  });
  const drop = await waitFor('WFNT-DROP', 10000);
  check(/notes\.txt 15 bytes/.test(drop), `file dropped: ${drop}`);

  // OpenFileDialog: the browser's file chooser (F9 in the sample).
  const chooser = page.waitForEvent('filechooser');
  await page.mouse.click(640, 600);
  await page.keyboard.press('F9');
  const fc = await chooser;
  await fc.setFiles([{ name: 'data.csv', mimeType: 'text/csv', buffer: Buffer.from('a,b\n1,2\n') }]);
  const opened = await waitFor('WFNT-OPEN', 10000);
  check(/OK .*data\.csv 8/.test(opened), `file opened: ${opened}`);

  // SaveFileDialog: the file is downloaded once written (F10).
  const download = page.waitForEvent('download', { timeout: 10000 });
  await page.keyboard.press('F10');
  const d = await download;
  check(d.suggestedFilename() === 'hello.txt', `file saved as a download: ${d.suggestedFilename()}`);
};
