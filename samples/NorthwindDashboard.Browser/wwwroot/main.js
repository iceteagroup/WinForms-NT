// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Starts the .NET runtime and WinForms-NT (docs/WASM.md): installs the hooks of winforms-nt.js before the
// WebAssembly module is instantiated (JSPI), registers winforms-nt.js for [JSImport], creates the desktop, runs Main.
// The query string is passed to Main as arguments: ?view=Sales -> --view Sales, ?tour -> --tour.
import { dotnet } from './_framework/dotnet.js';
import * as wfnt from './winforms-nt.js';

const start = performance.now();
// ?nojspi: behave as a browser without JavaScript Promise Integration (the loop cannot block: docs/WASM.md).
globalThis.__wfntNoJspi = new URLSearchParams(location.search).has('nojspi');
wfnt.installHooks();
const runtime = await dotnet.create();
runtime.setModuleImports('winforms-nt', wfnt);
wfnt.init(runtime);
globalThis.__wfntTimes = { runtimeReady: performance.now(), scriptStart: start };
// The backend's statistics for the measurements (tools/browser/scenarios/northwind.js: presents per scroll step).
globalThis.__wfnt = wfnt;
document.getElementById('loading')?.remove();
const args = [];
for (const [key, value] of new URLSearchParams(location.search)) {
  args.push(`--${key}`);
  if (value) {
    args.push(value);
  }
}

await runtime.runMain('NorthwindBrowser', args);
