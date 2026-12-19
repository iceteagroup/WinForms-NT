// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Emscripten library (linked with --js-library): the import that suspends the WebAssembly stack. The marker lets
// winforms-nt.js find the function among the imports (their names can be minified) and wrap it with
// WebAssembly.Suspending before the module is instantiated. See wfnt_browser.c.
mergeInto(LibraryManager.library, {
  wfnt_js_wait: function (milliseconds) {
    return globalThis.__wfntWait(milliseconds);
  },
  wfnt_js_wait__postset: '_wfnt_js_wait.__wfntSuspending = true;',
});
