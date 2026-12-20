"""Run a disposable TLS target, an Xray server and the application client on loopback."""
import http.server, json, os, pathlib, socket, ssl, subprocess, tempfile, threading, time, uuid, sys
ROOT = pathlib.Path(__file__).resolve().parents[1]
os.chdir(ROOT)
DLL = pathlib.Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
managed=pathlib.Path(os.environ['LOCALAPPDATA'])/'IsletBrowser/xray'
X=managed/json.loads((managed/'current.json').read_text(encoding='utf-8-sig'))['current']['folder']/'xray.exe'
class Fixture(http.server.BaseHTTPRequestHandler):
    # The test endpoint itself consumes a SOCKS request, never opens another connection.
    def handle(self):
        self.connection.settimeout(5)
        if self.rfile.read(1)!=b'\x05':return
        self.rfile.read(self.rfile.read(1)[0])
        self.wfile.write(b'\x05\x00')
        header=self.rfile.read(4)
        if header!=b'\x05\x01\x00\x03':return
        domain=self.rfile.read(self.rfile.read(1)[0])
        port=int.from_bytes(self.rfile.read(2),'big')
        if domain!=b'islet.test' or port!=8123:return
        self.wfile.write(b'\x05\x00\x00\x01\x7f\x00\x00\x01\x1f\xbb')
        super().handle()
    def do_GET(self):
        value = self.path[1:2]
        if value not in ('A','B','C','D'):
            self.send_error(404)
            return
        contents = """<!doctype html><meta name="route" content="%s"><output></output><p></p><script>
        const tag=document.querySelector('output');
        tag.textContent=(localStorage.getItem('probe')||'empty')+'|'+(document.cookie.split('probe=')[1]||'empty');
        localStorage.setItem('probe','%s');document.cookie='probe=%s; Max-Age=900; Path=/';
        document.querySelector('p').textContent=navigator.language+' / '+outerWidth+' / WebGL='+!!document.createElement('canvas').getContext('webgl')
        </script>""" % (self.server.route,value,value)
        self.send_response(200)
        self.send_header('Content-Type','text/html')
        self.end_headers()
        self.wfile.write(contents.encode())
    def log_message(self,*args):pass

def server():
    return http.server.ThreadingHTTPServer(('127.0.0.1',0),Fixture)

class Direct(http.server.BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def do_GET(self):
        if self.path=='/control':
            self.server.visits+=1
        self.send_response(200)
        self.send_header('Content-Type','text/html')
        self.end_headers()
        self.wfile.write(b'<output>direct</output>')

def run(directory):
    test=directory/'smoke.exe'
    subprocess.run([DLL,'/nologo','/nowarn:0649','/codepage:65001','/main:Smoke','/out:'+str(test),*['/r:'+x+'.dll' for x in ['System.Web.Extensions','System.Web','System.IO.Compression','System.IO.Compression.FileSystem','System.Security','System.Drawing','System.Windows.Forms']],*(ROOT/'src').glob('*.cs'),ROOT/'tests/Smoke.cs'],check=True)
    key=directory/'key.pem'
    crt=directory/'cert.pem'
    import datetime as dt
    from cryptography import x509
    from cryptography.hazmat.primitives import serialization as ser, hashes
    from cryptography.hazmat.primitives.asymmetric import rsa
    sk=rsa.generate_private_key(public_exponent=65537,key_size=2048)
    now=dt.datetime.now(dt.timezone.utc)
    subject=x509.Name([x509.NameAttribute(x509.NameOID.COMMON_NAME,'localhost')])
    cert=x509.CertificateBuilder().subject_name(subject).issuer_name(subject).public_key(sk.public_key()).serial_number(1).not_valid_before(now-dt.timedelta(days=1)).not_valid_after(now+dt.timedelta(days=1)).sign(sk,hashes.SHA256())
    key.write_bytes(sk.private_bytes(ser.Encoding.PEM,ser.PrivateFormat.PKCS8,ser.NoEncryption()))
    crt.write_bytes(cert.public_bytes(ser.Encoding.PEM))
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(crt,key)
    ctx.set_alpn_protocols(['h2','http/1.1'])
    with server() as web,server() as target,server() as second:
        web.route='primary'
        second.route='secondary'
        target.socket=ctx.wrap_socket(target.socket,server_side=True)
        for s in (web,target,second):
            threading.Thread(target=s.serve_forever,daemon=True).start()
        pair=subprocess.check_output([X,'x25519'],text=True).splitlines()
        private,public=[line.split(':',1)[1].strip() for line in pair[:2]]
        uid=str(uuid.uuid4())
        with socket.socket() as tmp:
            tmp.bind(('127.0.0.1',0))
            port=tmp.getsockname()[1]
        cfg={'log':{'loglevel':'error'},'inbounds':[{'listen':'127.0.0.1','port':port,'protocol':'vless',
            'settings':{'clients':[{'id':uid,'flow':'xtls-rprx-vision'}],'decryption':'none'},
            'streamSettings':{'network':'raw','security':'reality','realitySettings':{
                'target':'127.0.0.1:'+str(target.server_port),'serverNames':['localhost'],'privateKey':private,'shortIds':['ab12']}}}],
            'outbounds':[{'protocol':'socks','settings':{'servers':[{'address':'127.0.0.1','port':web.server_port}]}}]}
        link=f'vless://{uid}@127.0.0.1:{port}?encryption=none&security=reality&type=tcp&fp=chrome&sni=localhost&pbk={public}&sid=ab12&flow=xtls-rprx-vision#test'
        import base64
        def encode(value):
            return base64.urlsafe_b64encode(value.encode()).decode().rstrip('=')
        extra=[]
        for protocol in ('vmess','shadowsocks'):
            with socket.socket() as sock:
                sock.bind(('127.0.0.1',0))
                listen=sock.getsockname()[1]
            inbound=dict(tag=protocol,listen='127.0.0.1',port=listen,protocol=protocol)
            if protocol=='vmess':
                inbound.update(settings=dict(clients=[dict(id=uid)]),streamSettings=dict(network='httpupgrade',httpupgradeSettings=dict(path='/test')))
                extra.append('vmess://'+encode(json.dumps(dict(v='2',add='127.0.0.1',port=listen,id=uid,net='httpupgrade',path='/test'))))
            else:
                inbound.update(settings=dict(method='aes-256-gcm',password=uid,network='tcp'))
                extra.append('ss://'+encode('aes-256-gcm:'+uid)+'@127.0.0.1:'+str(listen))
            cfg['inbounds'].append(inbound)
        cfg['outbounds'].append(dict(tag='alternate',protocol='socks',settings=dict(servers=[dict(address='127.0.0.1',port=second.server_port)])))
        cfg['routing']=dict(rules=[dict(type='field',inboundTag=['shadowsocks'],outboundTag='alternate')])
        proc=subprocess.Popen([X,'run','-config','stdin:'],stdin=subprocess.PIPE,stdout=subprocess.DEVNULL)
        try:
            proc.stdin.write(json.dumps(cfg).encode())
            proc.stdin.close()
            time.sleep(.5)
            if proc.poll() is not None: raise RuntimeError('local fixture failed')
            with http.server.ThreadingHTTPServer(('127.0.0.1',0),Direct) as direct:
                direct.visits=0
                threading.Thread(target=direct.serve_forever,daemon=True).start()
                try:
                    subprocess.run([test,str(directory),str(direct.server_port),*sys.argv[1:]],input='\n'.join([link]+extra)+'\n',text=True,check=True,timeout=150)
                    if '--desktop' not in sys.argv:
                        assert direct.visits==1, direct.visits
                        print('PASS direct target saw only the positive control')
                finally:
                    direct.shutdown()
        finally:
            proc.terminate()
            proc.wait()
            target.shutdown()
            web.shutdown()
            second.shutdown()

(ROOT/'.work').mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(dir=ROOT/'.work',ignore_cleanup_errors=True) as name:
    run(pathlib.Path(name))


