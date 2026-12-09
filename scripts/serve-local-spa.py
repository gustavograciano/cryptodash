"""Serve the separate v2 static build on loopback; no API, secrets or old runtime changes."""
import argparse
import http.server
from pathlib import Path
from urllib.parse import unquote, urlsplit

parser = argparse.ArgumentParser()
parser.add_argument('--web-root', required=True)
args = parser.parse_args()
web = Path(args.web_root).resolve()
if not (web / 'index.html').is_file():
    raise RuntimeError('Published v2 frontend required')

class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=str(web), **kwargs)

    def do_GET(self):
        path = unquote(urlsplit(self.path).path).lstrip('/')
        if not (web / path).is_file() and not Path(path).suffix:
            self.path = '/index.html'
        super().do_GET()

    def end_headers(self):
        self.send_header('Cache-Control', 'no-cache')
        super().end_headers()

with http.server.ThreadingHTTPServer(('127.0.0.1', 8089), Handler) as server:
    server.serve_forever()
