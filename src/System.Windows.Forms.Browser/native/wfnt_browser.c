// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The blocking wait of the WinForms-NT message loop in the browser (docs/WASM.md, "Threading").
//
// BrowserPlatform.ProcessEvents calls wfnt_wait (a P/Invoke) when it has nothing to do. wfnt_wait calls the JavaScript
// import wfnt_js_wait (wfnt_browser.lib.js), which winforms-nt.js wraps with WebAssembly.Suspending (JavaScript Promise
// Integration) when the module is instantiated: while the managed code runs inside the WinForms loop started through
// WebAssembly.promising, the import returns a promise and the whole WebAssembly stack (managed frames, the Mono
// runtime, this function) is suspended until an event, a wakeup or the timeout resolves it. The browser keeps running
// its event loop meanwhile, so a modal loop (ShowDialog, MessageBox.Show, DoEvents) blocks only the managed code.

extern int wfnt_js_wait(int milliseconds);

int wfnt_wait(int milliseconds)
{
    return wfnt_js_wait(milliseconds);
}
