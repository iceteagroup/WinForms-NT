#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
"""Serves a published WinForms-NT browser app (the wwwroot folder) for local runs and the smoke tests (docs/WASM.md).

    tools/browser/serve.py <wwwroot> [port] [--isolate]

Serves the precompressed .br/.gz files when the browser accepts them (like a production server would), with the
WebAssembly MIME type, and no caching. --isolate adds the COOP/COEP headers that SharedArrayBuffer (WebAssembly
threads) needs; the default build (JSPI, one thread) does not need them.
"""
import http.server
import os
import sys

ROOT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else '.')
PORT = int(sys.argv[2]) if len(sys.argv) > 2 and sys.argv[2].isdigit() else 8090
ISOLATE = '--isolate' in sys.argv

TYPES = {
    '.wasm': 'application/wasm', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json',
    '.html': 'text/html; charset=utf-8', '.dat': 'application/octet-stream', '.png': 'image/png', '.css': 'text/css',
    '.ttf': 'font/ttf', '.woff2': 'font/woff2', '.ico': 'image/x-icon', '.svg': 'image/svg+xml',
}


class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=ROOT, **kwargs)

    def log_message(self, fmt, *args):
        pass

    def end_headers(self):
        self.send_header('Cache-Control', 'no-store')
        if ISOLATE:
            self.send_header('Cross-Origin-Opener-Policy', 'same-origin')
            self.send_header('Cross-Origin-Embedder-Policy', 'require-corp')
        super().end_headers()

    def do_GET(self):
        path = self.translate_path(self.path.split('?', 1)[0])
        if os.path.isdir(path):
            path = os.path.join(path, 'index.html')
        if not os.path.isfile(path):
            self.send_error(404)
            return
        accept = self.headers.get('Accept-Encoding', '')
        encoding = None
        served = path
        for ext, name in (('.br', 'br'), ('.gz', 'gzip')):
            if name in accept and os.path.isfile(path + ext):
                served, encoding = path + ext, name
                break
        with open(served, 'rb') as f:
            data = f.read()
        self.send_response(200)
        self.send_header('Content-Type', TYPES.get(os.path.splitext(path)[1], 'application/octet-stream'))
        if encoding:
            self.send_header('Content-Encoding', encoding)
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)


if __name__ == '__main__':
    http.server.ThreadingHTTPServer(('127.0.0.1', PORT), Handler).serve_forever()
