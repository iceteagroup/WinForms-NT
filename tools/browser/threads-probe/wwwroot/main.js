// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
// Starts Main (on the runtime's worker thread with WasmEnableThreads), then posts "DOM events" from the browser's
// main thread while Main blocks waiting for them: through a synchronous and an asynchronous [JSExport], then through
// a counter in the shared WebAssembly memory (Atomics).
import { dotnet } from './_framework/dotnet.js';

const context = document.getElementById('c').getContext('2d');
globalThis.probePresent = (frame) => { context.fillStyle = `rgb(${frame % 256},0,0)`; context.fillRect(0, 0, 8, 8); };
const runtime = await dotnet.create();
const exports = await runtime.getAssemblyExports('ThreadsProbe');
globalThis.probeReady = (counter) => {
  console.log(`PROBE page: Main is running; crossOriginIsolated=${crossOriginIsolated}; memory shared=${runtime.Module.HEAP32.buffer instanceof SharedArrayBuffer}`);
  let n = 0;
  const timer = setInterval(() => {
    n++;
    try {
      exports.Probe.Post(`sync ${n}`);
    } catch (e) {
      console.log('PROBE sync export failed: ' + e.message);
    }

    exports.Probe.PostAsync(`async ${n}`).catch((e) => console.log('PROBE async export failed: ' + e.message));
    if (n === 3) {
      clearInterval(timer);
    }
  }, 300);
  let m = 0;
  setTimeout(() => {
    const t = setInterval(() => {
      Atomics.add(runtime.Module.HEAP32, counter >> 2, 1);
      if (++m === 3) {
        clearInterval(t);
      }
    }, 300);
  }, 4300);
};
await runtime.runMain();
