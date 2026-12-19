// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Starts the .NET runtime and WinForms-NT (docs/WASM.md): installs the hooks of winforms-nt.js before the WebAssembly
// module is instantiated (JavaScript Promise Integration), registers winforms-nt.js for [JSImport], creates the desktop
// and runs the application's Main. The WinForms-NT project SDK uses this file unless the project has its own
// wwwroot/main.js. The query string is passed to Main as arguments (?page=x -> --page x); ?nojspi runs the page as in a
// browser without JavaScript Promise Integration (Safari, Firefox).
import { dotnet } from './_framework/dotnet.js';
import * as wfnt from './winforms-nt.js';

const query = new URLSearchParams(location.search);
if (query.has('nojspi')) {
  globalThis.__wfntNoJspi = true;
}

wfnt.installHooks();
const runtime = await dotnet.create();
runtime.setModuleImports('winforms-nt', wfnt);
wfnt.init(runtime);
document.getElementById('loading')?.remove();
const args = [];
for (const [key, value] of query) {
  args.push(`--${key}`);
  if (value) {
    args.push(value);
  }
}

await runtime.runMain(runtime.getConfig().mainAssemblyName, args);
