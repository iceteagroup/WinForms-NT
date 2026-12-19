// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The documents of web views that the application writes (NavigateToString, a custom scheme's answer), for the
// display client (winforms-nt.js), imported by it.
//
// The page's Content Security Policy allows its own scripts only, and an iframe's srcdoc document inherits it: the
// application's documents would run none of their scripts, their inline handlers or the scripts the application runs
// in them. So they are served by a service worker of the page (remote-webview-sw.js), at an address of the page's origin
// under webview/, with a policy of their own: the iframe navigates there, and its document is of the page's origin (the
// page scripts it, as WebView2's host does). Service workers exist in secure contexts only (HTTPS, localhost): elsewhere
// the document is a srcdoc, shown without its scripts.

let worker = null;
let next = 0;

// The service worker, active (null: none, or it could not be registered).
function ready() {
  if (!worker) {
    worker = (async () => {
      if (!window.isSecureContext || !navigator.serviceWorker) {
        return null;
      }

      try {
        const registration = await navigator.serviceWorker.register('remote-webview-sw.js', { scope: 'webview/' });
        const candidate = registration.active ?? registration.waiting ?? registration.installing;
        if (candidate && candidate.state !== 'activated') {
          await new Promise((resolve) => {
            candidate.addEventListener('statechange', () => {
              if (candidate.state === 'activated' || candidate.state === 'redundant') {
                resolve();
              }
            });
          });
        }

        return registration.active;
      } catch (e) {
        console.warn('WinForms-NT: web views have no service worker; their documents run no scripts', e);
        return null;
      }
    })();
  }

  return worker;
}

/** The address of a document the worker serves (its path under webview/), for the pages that ask whether a frame shows it. */
export function isWorkerDocument(href) {
  try {
    return new URL(href).pathname.startsWith(new URL('webview/', location.href).pathname);
  } catch {
    return false;
  }
}

/**
 * Shows an HTML document of the application in a frame: through the service worker (its scripts run), else as srcdoc.
 * A later call for the same frame wins over one still waiting.
 */
export async function showDocument(frame, html) {
  const ticket = ++next;
  frame.__wfntTicket = ticket;
  const active = await ready();
  if (frame.__wfntTicket !== ticket) {
    return;
  }

  if (active) {
    const path = new URL(`webview/${ticket}`, location.href).pathname;
    const stored = await new Promise((resolve) => {
      const channel = new MessageChannel();
      channel.port1.onmessage = () => resolve(true);
      setTimeout(() => resolve(false), 2000);
      active.postMessage({ path, html }, [channel.port2]);
    });
    if (frame.__wfntTicket !== ticket) {
      return;
    }

    if (stored) {
      frame.removeAttribute('srcdoc');
      frame.src = path;
      return;
    }
  }

  frame.removeAttribute('src');
  frame.srcdoc = html;
}
