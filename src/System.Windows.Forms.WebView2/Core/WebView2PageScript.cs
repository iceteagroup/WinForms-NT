// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;

namespace Microsoft.Web.WebView2.Core;

/// <summary>
///  The page side of the WebView2 control: <c>window.chrome.webview</c> as in Microsoft's WebView2 (<c>postMessage</c>,
///  <c>addEventListener('message')</c>, <c>hostObjects</c> and <c>hostObjects.sync</c>), built on the web message
///  channel of <c>IPlatformWebView</c> (<c>__wfntPostMessage</c>, <c>__wfntSendSync</c>, <c>__wfntReceiveMessage</c>).
///  It replaces the native <c>chrome.webview</c> of Edge WebView2 too (its host captured the native channels first), so
///  messages and host objects take the same path on every engine.
/// </summary>
/// <remarks>
///  Messages to the host (JSON objects with a type <c>t</c>): <c>wv2.msg</c> (<c>j</c>: the posted message as JSON),
///  <c>wv2.host</c> (a host object call: object <c>o</c>, kind <c>k</c> = <c>call</c>/<c>get</c>/<c>set</c>, member
///  <c>m</c>, arguments <c>a</c>, and <c>id</c> when asynchronous), <c>wv2.dcl</c> (DOMContentLoaded),
///  <c>wv2.close</c> (<c>window.close()</c>). Messages to the page: <c>wv2.msg</c> (<c>j</c>: JSON, or <c>s</c>: a
///  string) and <c>wv2.result</c> (<c>id</c>, <c>r</c> or <c>e</c>).
/// </remarks>
internal static class WebView2PageScript
{
    internal const string MessageType = "wv2.msg";
    internal const string HostCallType = "wv2.host";
    internal const string ResultType = "wv2.result";
    internal const string DomContentLoadedType = "wv2.dcl";
    internal const string CloseType = "wv2.close";

    /// <summary>The value a synchronous property read returns for a method (the page then returns a function).</summary>
    internal const string MethodMarker = "$wv2method";

    internal const string Script = """
        (function () {
          if (window.__wfntWebView2) { return; }
          var listeners = {}, pending = {}, callId = 0;
          function post(o) { if (window.__wfntPostMessage) { window.__wfntPostMessage(JSON.stringify(o)); } }
          var webview = {
            postMessage: function (message) {
              var json = JSON.stringify(message);
              post({ t: 'wv2.msg', j: json === undefined ? 'null' : json });
            },
            postMessageWithAdditionalObjects: function (message) { webview.postMessage(message); },
            addEventListener: function (type, listener) {
              if (!listener) { return; }
              var list = listeners[type] || (listeners[type] = []);
              if (list.indexOf(listener) < 0) { list.push(listener); }
            },
            removeEventListener: function (type, listener) {
              var list = listeners[type], i = list ? list.indexOf(listener) : -1;
              if (i >= 0) { list.splice(i, 1); }
            },
            releaseBuffer: function () { }
          };
          function dispatch(type, data) {
            var event;
            try { event = new MessageEvent(type, { data: data }); } catch (e) { event = { type: type, data: data }; }
            try { Object.defineProperty(event, 'source', { value: webview }); } catch (e) { }
            try { Object.defineProperty(event, 'additionalObjects', { value: [] }); } catch (e) { }
            (listeners[type] || []).slice().forEach(function (l) {
              try {
                if (typeof l === 'function') { l.call(webview, event); } else if (l && typeof l.handleEvent === 'function') { l.handleEvent(event); }
              } catch (err) { setTimeout(function () { throw err; }); }
            });
          }

          function callHost(sync, o, k, m, args) {
            var msg = { t: 'wv2.host', o: o, k: k, m: m, a: args };
            if (sync) {
              if (!window.__wfntSendSync) { throw new Error('chrome.webview.hostObjects.sync is not available on this web engine.'); }
              var r = JSON.parse(window.__wfntSendSync(JSON.stringify(msg)) || '{}');
              if (r.e) { throw new Error(r.e); }
              return r.r;
            }
            return new Promise(function (resolve, reject) {
              msg.id = ++callId;
              pending[msg.id] = { resolve: resolve, reject: reject };
              post(msg);
            });
          }
          function args(a) { return Array.prototype.slice.call(a); }
          function isMethod(v) { return v && typeof v === 'object' && v['$wv2method'] === true; }
          function hostObject(sync, name) {
            return new Proxy({}, {
              get: function (t, member) {
                if (typeof member !== 'string' || member === 'toJSON') { return undefined; }
                if (member === 'then') { return undefined; }
                if (sync) {
                  var value = callHost(true, name, 'get', member, []);
                  return isMethod(value) ? function () { return callHost(true, name, 'call', member, args(arguments)); } : value;
                }
                var f = function () { return callHost(false, name, 'call', member, args(arguments)); };
                f.then = function (resolve, reject) {
                  return callHost(false, name, 'get', member, []).then(function (v) { return isMethod(v) ? undefined : v; }).then(resolve, reject);
                };
                return f;
              },
              set: function (t, member, value) {
                if (typeof member !== 'string') { return false; }
                if (sync) { callHost(true, name, 'set', member, [value]); } else { callHost(false, name, 'set', member, [value]).catch(function () { }); }
                return true;
              }
            });
          }
          function root(sync) {
            var cache = {};
            var options = { forceLocalProperties: [], log: function () { }, shouldSerializeDates: false, defaultSyncProxy: false, forceAsyncMethodMatches: [], ignoreMemberNotFoundError: false };
            return new Proxy({}, {
              get: function (t, name) {
                if (typeof name !== 'string' || name === 'then' || name === 'toJSON') { return undefined; }
                if (name === 'options') { return options; }
                if (name === 'cleanupSome') { return function () { }; }
                if (name === 'sync' && !sync) { return syncRoot; }
                return cache[name] || (cache[name] = hostObject(sync, name));
              }
            });
          }
          var syncRoot = root(true);
          webview.hostObjects = root(false);

          var previous = window.__wfntReceiveMessage;
          window.__wfntReceiveMessage = function (s) {
            var m = null;
            try { m = JSON.parse(s); } catch (e) { }
            if (m && m.t === 'wv2.msg') {
              var data = 's' in m ? m.s : JSON.parse(m.j);
              dispatch('message', data);
              return;
            }
            if (m && m.t === 'wv2.result') {
              var p = pending[m.id];
              if (p) {
                delete pending[m.id];
                if (m.e) { p.reject(new Error(m.e)); } else { p.resolve(m.r); }
              }
              return;
            }
            if (previous) { previous(s); }
          };

          var chrome = window.chrome;
          if (!chrome || typeof chrome !== 'object') {
            chrome = {};
            try { Object.defineProperty(window, 'chrome', { value: chrome, configurable: true, writable: true }); } catch (e) { window.chrome = chrome; }
          }
          try { Object.defineProperty(chrome, 'webview', { value: webview, configurable: true, writable: true, enumerable: true }); } catch (e) { try { chrome.webview = webview; } catch (e2) { } }
          Object.defineProperty(window, '__wfntWebView2', { value: webview });

          document.addEventListener('DOMContentLoaded', function () { post({ t: 'wv2.dcl' }); });
          try { window.close = function () { post({ t: 'wv2.close' }); }; } catch (e) { }
        })();
        """;

    /// <summary>The message to the page for <see cref="CoreWebView2.PostWebMessageAsJson"/>.</summary>
    internal static string JsonMessage(string json) => JsonSerializer.Serialize(new Dictionary<string, string> { ["t"] = MessageType, ["j"] = json });

    /// <summary>The message to the page for <see cref="CoreWebView2.PostWebMessageAsString"/>.</summary>
    internal static string StringMessage(string text) => JsonSerializer.Serialize(new Dictionary<string, string> { ["t"] = MessageType, ["s"] = text });
}
