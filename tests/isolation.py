"""Run four real browser launches per engine. Only the temporary profiles touch this loopback origin."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import os, subprocess, tempfile, threading

ROOT = Path(__file__).resolve().parents[1]
os.chdir(ROOT)
CSC = Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
counts = {}

class Page(BaseHTTPRequestHandler):
    def log_message(self,*args): pass

    def do_GET(self):
        key = self.path.split('?')[0]
        cache = 'no-store'
        if key.endswith('/asset'):
            counts[key] = n = counts.get(key,0)+1
            # Distinct values on the first and second network visits, then only cache hits are valid.
            body = {1:b'A',2:b'B'}.get(n,b'unexpected')
            cache = 'public, max-age=3600'
            kind = 'text/plain'
        elif key.endswith(('/sw-A.js','/sw-B.js')):
            body = b'self.oninstall=event=>event.waitUntil(self.skipWaiting())'
            kind = 'application/javascript'
        elif key.endswith('/'):
            body = Path('tests/isolation.html').read_bytes()
            kind = 'text/html; charset=utf-8'
        else:
            return self.send_error(404)
        self.send_response(200)
        self.send_header('Content-Type',kind)
        self.send_header('Cache-Control',cache)
        self.send_header('Content-Length',str(len(body)))
        self.end_headers()
        self.wfile.write(body)

Path('.work').mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(dir=ROOT/'.work',ignore_cleanup_errors=True) as tmp, ThreadingHTTPServer(('127.0.0.1',0),Page) as server:
    exe = Path(tmp)/'isolation.exe'
    libs = ['System.Web.Extensions','System.Web','System.IO.Compression','System.IO.Compression.FileSystem','System.Security','System.Drawing','System.Windows.Forms']
    subprocess.run([CSC,'/nologo','/nowarn:0649','/codepage:65001','/main:Isolation','/out:'+str(exe),
                    *['/r:'+lib+'.dll' for lib in libs],*Path('src').glob('*.cs'),ROOT/'tests/Isolation.cs'],check=True)
    threading.Thread(target=server.serve_forever,daemon=True).start()
    try:
        subprocess.run([exe,tmp,'http://127.0.0.1:'+str(server.server_port)],check=True)
        assert counts and all(n==2 for n in counts.values()),counts
    finally:
        server.shutdown()
