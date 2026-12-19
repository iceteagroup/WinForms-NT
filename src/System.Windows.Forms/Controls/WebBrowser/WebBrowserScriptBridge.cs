// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>
///  The script side of <see cref="WebBrowser"/>: a script injected in every document (<see cref="Script"/>) that gives
///  the host a small DOM protocol (<c>window.__wfnt.dom(request)</c>, used by <see cref="HtmlDocument"/>,
///  <see cref="HtmlElement"/> and <see cref="HtmlWindow"/>), forwards DOM events, and implements
///  <c>window.external</c> over the web message channel of <see cref="Platform.IPlatformWebView"/>.
/// </summary>
/// <remarks>
///  <para>
///   Requests are JSON objects with an <c>op</c> and arguments; the answer is <c>{"r": value}</c> or
///   <c>{"e": "message"}</c>. DOM nodes are referred to by handles: <c>h</c> = 0 is the document, -1 the window, other
///   numbers are elements registered by the script. An element value is <c>{"$el": handle, "tag": "DIV"}</c>.
///  </para>
///  <para>
///   Messages from the page are JSON objects with a type <c>t</c>: <c>event</c> (a DOM event the host listens to),
///   <c>ext</c> (a <c>window.external</c> call), <c>error</c> (an uncaught script error). The host answers <c>ext</c>
///   calls with <c>extResult</c> messages, or synchronously when the engine supports <c>__wfntSendSync</c>.
///  </para>
/// </remarks>
internal static class WebBrowserScriptBridge
{
    internal const string DomCallPrefix = "window.__wfnt.dom(";

    internal const string Script = """
        (function () {
          if (window.__wfnt) { return; }
          var ids = new WeakMap(), nodes = new Map(), nextId = 1, listeners = {}, pending = {}, callId = 0;
          function handle(n) {
            var id = ids.get(n);
            if (!id) { id = nextId++; ids.set(n, id); nodes.set(id, n); }
            return id;
          }
          function el(n) { return n && n.nodeType === 1 ? { '$el': handle(n), tag: n.tagName } : null; }
          function list(c) { var r = []; for (var i = 0; i < c.length; i++) { if (c[i].nodeType === 1) { r.push(el(c[i])); } } return r; }
          function node(h) {
            if (h === 0) { return document; }
            if (h === -1) { return window; }
            var n = nodes.get(h);
            if (!n) { throw new Error('The element is no longer available.'); }
            return n;
          }
          function wrap(v) {
            if (v === undefined || v === null) { return null; }
            if (typeof v === 'object' && v.nodeType === 1) { return el(v); }
            if (Array.isArray(v)) { return v.map(wrap); }
            if (typeof v === 'function') { return String(v); }
            if (typeof v === 'object') { try { JSON.stringify(v); return v; } catch (e) { return String(v); } }
            return v;
          }
          function unwrap(v) { return v && typeof v === 'object' && '$el' in v ? node(v['$el']) : v; }
          function post(o) { if (window.__wfntPostMessage) { window.__wfntPostMessage(JSON.stringify(o)); } }
          function rect(r) { return { x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) }; }
          function info(e) {
            return {
              type: e.type, clientX: e.clientX || 0, clientY: e.clientY || 0, offsetX: e.offsetX || 0, offsetY: e.offsetY || 0,
              x: e.pageX || 0, y: e.pageY || 0, buttons: e.buttons || 0, keyCode: e.keyCode || 0,
              altKey: !!e.altKey, ctrlKey: !!e.ctrlKey, shiftKey: !!e.shiftKey,
              from: el(e.type === 'mouseout' || e.type === 'mouseleave' ? e.target : e.relatedTarget),
              to: el(e.type === 'mouseout' || e.type === 'mouseleave' ? e.relatedTarget : e.target)
            };
          }
          var ops = {
            doc: function () {
              var d = document, dt = d.doctype;
              return {
                title: d.title, url: location.href, contentType: d.contentType || 'text/html', charset: d.characterSet || '',
                domain: d.domain || '', cookie: (function () { try { return d.cookie; } catch (e) { return ''; } })(),
                dir: d.dir || '', readyState: d.readyState, hasFocus: d.hasFocus(),
                html: (dt ? '<!DOCTYPE ' + dt.name + '>' : '') + (d.documentElement ? d.documentElement.outerHTML : '')
              };
            },
            byId: function (a) { return el(document.getElementById(a.id)); },
            byTag: function (a) { return list(node(a.h || 0).getElementsByTagName(a.tag)); },
            byName: function (a) { return list(document.getElementsByName(a.name)); },
            coll: function (a) { var d = document; return list(a.n === 'links' ? d.links : a.n === 'images' ? d.images : a.n === 'forms' ? d.forms : node(a.h || 0).getElementsByTagName('*')); },
            children: function (a) { return list(node(a.h).children); },
            body: function () { return el(document.body); },
            active: function () { return el(document.activeElement); },
            fromPoint: function (a) { return el(document.elementFromPoint(a.x, a.y)); },
            create: function (a) { return el(document.createElement(a.tag)); },
            rel: function (a) {
              var n = node(a.h);
              return el(a.r === 'parent' ? n.parentElement : a.r === 'first' ? n.firstElementChild : a.r === 'next' ? n.nextElementSibling : n.offsetParent);
            },
            get: function (a) { return wrap(node(a.h)[a.p]); },
            set: function (a) { node(a.h)[a.p] = unwrap(a.v); return null; },
            getAttr: function (a) { var n = node(a.h), v = n.getAttribute(a.n); if (v === null && a.n in n) { v = n[a.n]; } return v === null || v === undefined ? '' : String(v); },
            setAttr: function (a) { node(a.h).setAttribute(a.n, a.v); return null; },
            style: function (a) { var n = node(a.h); if ('v' in a) { n.style.cssText = a.v; return null; } return n.style.cssText; },
            rect: function (a) {
              var n = node(a.h);
              if (a.k === 'client') { return { x: n.clientLeft, y: n.clientTop, w: n.clientWidth, h: n.clientHeight }; }
              if (a.k === 'scroll') { return { x: n.scrollLeft, y: n.scrollTop, w: n.scrollWidth, h: n.scrollHeight }; }
              if (a.k === 'offset') { return { x: n.offsetLeft, y: n.offsetTop, w: n.offsetWidth, h: n.offsetHeight }; }
              return rect(n.getBoundingClientRect());
            },
            call: function (a) {
              var t = node(a.h), f = t[a.m];
              if (typeof f !== 'function') { return wrap(f); }
              return wrap(f.apply(t, (a.args || []).map(unwrap)));
            },
            invoke: function (a) {
              var f = window[a.n];
              if (typeof f !== 'function') { throw new Error(a.n + ' is not a function'); }
              return wrap(f.apply(window, (a.args || []).map(unwrap)));
            },
            insert: function (a) {
              var n = node(a.h), c = node(a.c);
              return el(a.w ? n.insertAdjacentElement(a.w, c) : n.appendChild(c));
            },
            raise: function (a) { node(a.h).dispatchEvent(new Event(a.e, { bubbles: true, cancelable: true })); return null; },
            listen: function (a) {
              var key = a.h + ':' + a.e, t = node(a.h);
              if (a.off) {
                if (listeners[key]) { t.removeEventListener(a.e, listeners[key]); delete listeners[key]; }
                return null;
              }
              if (!listeners[key]) {
                listeners[key] = function (e) { post({ t: 'event', h: a.h, e: a.e, ev: info(e) }); };
                t.addEventListener(a.e, listeners[key]);
              }
              return null;
            },
            write: function (a) { document.open(); document.write(a.v); document.close(); return null; },
            exec: function (a) { return document.execCommand(a.c, !!a.ui, a.v); },
            history: function (a) { if (a.n === 'go') { history.go(a.v); return null; } return history.length; },
            window: function (a) {
              if (a.m === 'info') {
                return { name: window.name, x: window.screenX, y: window.screenY, w: window.innerWidth, h: window.innerHeight, status: window.status || '', closed: window.closed, frames: window.frames.length };
              }
              if (a.m === 'set') { window[a.p] = a.v; return null; }
              return wrap(window[a.m].apply(window, a.args || []));
            }
          };
          window.__wfnt = {
            dom: function (a) {
              try { return { r: ops[a.op](a) }; } catch (e) { return { e: String(e && e.message || e) }; }
            }
          };
          var previousReceive = window.__wfntReceiveMessage;
          window.__wfntReceiveMessage = function (s) {
            var m;
            try { m = JSON.parse(s); } catch (e) { m = null; }
            if (m && m.t === 'extResult' && pending[m.id]) {
              var p = pending[m.id];
              delete pending[m.id];
              if (m.e) { p.reject(new Error(m.e)); } else { p.resolve(m.r); }
              return;
            }
            if (previousReceive) { previousReceive(s); }
          };
          function callHost(name, args) {
            var msg = { t: 'ext', m: name, a: args.map(wrap) };
            if (window.__wfntSendSync) {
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
          var external = new Proxy({}, {
            get: function (t, name) {
              if (typeof name !== 'string' || name === 'then' || name === 'toJSON') { return undefined; }
              return function () { return callHost(name, Array.prototype.slice.call(arguments)); };
            }
          });
          try { Object.defineProperty(window, 'external', { value: external, configurable: true, writable: true }); } catch (e) { }
          window.addEventListener('error', function (e) {
            post({ t: 'error', message: String(e.message || ''), url: String(e.filename || location.href), line: e.lineno || 0 });
          });
        })();
        """;

    /// <summary>The script that sends <paramref name="request"/> to the page's DOM protocol.</summary>
    internal static string DomCall(Dictionary<string, object?> request)
        => DomCallPrefix + JsonSerializer.Serialize(request) + ")";

    /// <summary>Converts a JSON value of the protocol to a .NET value (elements become <see cref="HtmlElement"/>).</summary>
    internal static object? ToObject(JsonElement value, HtmlDocument? document)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return value.GetString();
            case JsonValueKind.Number:
                if (value.TryGetInt32(out int i))
                {
                    return i;
                }

                return value.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.Array:
                {
                    object?[] array = new object?[value.GetArrayLength()];
                    int index = 0;
                    foreach (JsonElement item in value.EnumerateArray())
                    {
                        array[index++] = ToObject(item, document);
                    }

                    return array;
                }

            case JsonValueKind.Object:
                if (document is not null && TryGetElement(value, document) is { } element)
                {
                    return element;
                }

                return value.GetRawText();
            default:
                return null;
        }
    }

    internal static HtmlElement? TryGetElement(JsonElement value, HtmlDocument document)
    {
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$el", out JsonElement h) && h.TryGetInt32(out int handle))
        {
            string tag = value.TryGetProperty("tag", out JsonElement t) ? t.GetString() ?? string.Empty : string.Empty;
            return new HtmlElement(document, handle, tag);
        }

        return null;
    }

    /// <summary>Converts a .NET value to a value of the protocol (elements become handles).</summary>
    internal static object? FromObject(object? value) => value switch
    {
        null => null,
        HtmlElement element => new Dictionary<string, object?> { ["$el"] = element.Handle },
        string or bool or char => value,
        DBNull => null,
        IConvertible convertible when IsNumber(value) => Convert.ToDouble(convertible, CultureInfo.InvariantCulture),
        Array array => array.Cast<object?>().Select(FromObject).ToArray(),
        _ => value.ToString(),
    };

    /// <summary>
    ///  Invokes the member <paramref name="name"/> of a .NET object for page script (<c>window.external</c>, the host
    ///  objects of the WebView2 control): public methods and properties found by reflection, case-insensitive like
    ///  IDispatch, the JSON arguments converted to the parameter types. Returns the result as a .NET value.
    /// </summary>
    /// <exception cref="MissingMethodException">No member of that name takes these arguments.</exception>
    /// <exception cref="TargetInvocationException">The member threw.</exception>
    internal static object? InvokeMember(object target, string name, ScriptMemberKind kind, JsonElement[] args, HtmlDocument? document)
    {
        Type type = target.GetType();

        // Prefer an overload with exactly the number of arguments.
        MethodInfo? method = null;
        if (kind is ScriptMemberKind.Auto or ScriptMemberKind.Call)
        {
            foreach (MethodInfo candidate in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase) || candidate.IsSpecialName)
                {
                    continue;
                }

                ParameterInfo[] parameters = candidate.GetParameters();
                int required = parameters.Count(p => !p.IsOptional);
                if (args.Length >= required && args.Length <= parameters.Length)
                {
                    if (method is null || parameters.Length == args.Length)
                    {
                        method = candidate;
                    }
                }
            }
        }

        if (method is not null)
        {
            ParameterInfo[] parameters = method.GetParameters();
            object?[] values = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                values[i] = i < args.Length ? ConvertArgument(args[i], parameters[i].ParameterType, document) : parameters[i].DefaultValue;
            }

            return method.Invoke(target, values);
        }

        PropertyInfo? property = kind == ScriptMemberKind.Call
            ? null
            : type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (property is not null && args.Length == 0 && property.CanRead && kind != ScriptMemberKind.Set)
        {
            return property.GetValue(target);
        }

        if (property is not null && args.Length == 1 && property.CanWrite && kind != ScriptMemberKind.Get)
        {
            property.SetValue(target, ConvertArgument(args[0], property.PropertyType, document));
            return null;
        }

        throw new MissingMethodException(type.Name, name);
    }

    /// <summary>Converts a JSON argument of the page to <paramref name="type"/>.</summary>
    internal static object? ConvertArgument(JsonElement value, Type type, HtmlDocument? document)
    {
        object? raw = ToObject(value, document);
        if (type == typeof(object) || (raw is not null && type.IsInstanceOfType(raw)))
        {
            return raw;
        }

        Type target = Nullable.GetUnderlyingType(type) ?? type;
        if (raw is null)
        {
            return type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;
        }

        if (target == typeof(string))
        {
            return raw is double d ? d.ToString(CultureInfo.InvariantCulture) : raw.ToString();
        }

        if (target.IsEnum)
        {
            return raw is string s ? Enum.Parse(target, s, ignoreCase: true) : Enum.ToObject(target, Convert.ToInt64(raw, CultureInfo.InvariantCulture));
        }

        if (raw is object?[] array && target.IsArray)
        {
            Type element = target.GetElementType()!;
            Array result = Array.CreateInstance(element, array.Length);
            int i = 0;
            foreach (JsonElement item in value.EnumerateArray())
            {
                result.SetValue(ConvertArgument(item, element, document), i++);
            }

            return result;
        }

        return Convert.ChangeType(raw, target, CultureInfo.InvariantCulture);
    }

    private static bool IsNumber(object value) => value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;
}

/// <summary>How <see cref="WebBrowserScriptBridge.InvokeMember"/> finds the member.</summary>
internal enum ScriptMemberKind
{
    /// <summary>A method, else a property get (no argument) or set (one argument): <c>window.external</c>.</summary>
    Auto,

    /// <summary>A method only.</summary>
    Call,

    /// <summary>A property get only.</summary>
    Get,

    /// <summary>A property set only.</summary>
    Set,
}
