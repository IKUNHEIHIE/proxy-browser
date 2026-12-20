"""Measure UI defaults against a loopback page. No IP lookup, user profile or remote proxy."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import tempfile, threading, subprocess, os, json
root=Path(__file__).resolve().parents[1]
os.chdir(root)
csc=Path(os.environ["WINDIR"])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
html=Path('src/inspect.html').read_text(encoding='utf8')
mark="document.body.dataset.worker=worker?'ready':'missing'"
assert mark in html
html=html.replace("default-src 'none';","default-src 'none'; connect-src 'self';",1).replace(mark,"""
navigator.permissions.query({name:'geolocation'}).then(permission =>
  fetch(location.pathname,{method:'POST',body:JSON.stringify({
    total,fail,issues,geo:permission.state,expected:opts.get('lang'),lang:main.lang,
    worker:worker?.lang,locale:main.locale,zone:main.zone,window:[outerWidth,outerHeight,innerWidth,innerHeight],
    available:[screen.availWidth,screen.availHeight],screen:[screen.width,screen.height],dpr:devicePixelRatio
  })})
).then(()=>document.title='LocalAuditDone')""")
db={}
class Page(BaseHTTPRequestHandler):
    def log_message(self,*args):pass
    def do_GET(self):
        if self.path=='/favicon.ico':return self.send_error(404)
        db[self.path]={'header':self.headers.get('Accept-Language')}
        body=html.encode()
        self.send_response(200)
        self.send_header('Content-Type','text/html; charset=utf-8')
        self.send_header('Cache-Control','no-store')
        self.send_header('Content-Length',str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def do_POST(self):
        db[self.path].update(json.loads(self.rfile.read(int(self.headers['Content-Length']))))
        self.send_response(204)
        self.end_headers()
form="""import fs from 'node:fs'; import {initialForm,prepare,graphicsDefaults} from './frontend/model.mjs';
const state=JSON.parse(fs.readFileSync(process.argv[1]+'/state.json','utf8'));
const base=initialForm(state,{},'new','*')
if(!base.portGuard || base.geo!=='ip'||base.geoAllow||base.engine!==state.fpKey || base.warp || base.varyFonts || base.noGPU || base.colorProfile!=='srgb')throw Error('Chromix default')
const items=['Chrome','CMX-A','CMX-B','CMX-C','CMX-UI'].map(name=>{
 const f={...base,name}
 if(name==='CMX-A')Object.assign(f,{screen:'1280x720',size:'1920,1080'})
 if(name==='CMX-B')Object.assign(f,{screen:'1366x768',geo:''})
 if(name==='CMX-C')Object.assign(f,{screen:'1440x900',zoom:'1.25'})
 if(name==='Chrome')Object.assign(f,{engine:'Chrome'},graphicsDefaults('Chrome',state))
 return prepare(f,'new',state)[1].profile
})
fs.writeFileSync(process.argv[1]+'/forms.json',JSON.stringify({op:'add',items}))"""
(root/'.work').mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(dir=root/'.work',ignore_cleanup_errors=True) as tmp, ThreadingHTTPServer(('127.0.0.1',0),Page) as server:
    exe=Path(tmp)/'test.exe'
    libs=['System.Web.Extensions','System.Web','System.IO.Compression','System.IO.Compression.FileSystem','System.Security','System.Drawing','System.Windows.Forms']
    subprocess.run([csc,'/nologo','/nowarn:0649','/codepage:65001','/main:DefaultReview','/out:'+str(exe),*['/r:'+lib+'.dll' for lib in libs],*Path('src').glob('*.cs'),root/'tests/DefaultReview.cs'],check=True)
    subprocess.run([exe,tmp],check=True)
    subprocess.run(['node','--input-type=module','-e',form,tmp],check=True)
    threading.Thread(target=server.serve_forever,daemon=True).start()
    try:subprocess.run([exe,tmp,'http://127.0.0.1:'+str(server.server_port)],check=True)
    finally:
        server.shutdown()
        Path('.work/defaults012.json').write_text(json.dumps(db,ensure_ascii=False,indent=1),encoding='utf8')
assert len(db)==15, len(db)
for k,v in db.items():
    print(k, v.get('total'),v.get('fail'),v.get('header'),v.get('locale'),v.get('screen'),v.get('window'),v.get('dpr'))
    assert v['fail']==0 and v['total']>0,k
    assert v['expected']==v['lang']==v['worker']==v['header'].split(',')[0],k
    if not k.endswith('-2'):
        assert v['lang']=='ja-JP',k
    assert v['lang'].split('-')[0]==v['locale'].split('-')[0],k
    if not k.startswith('/CMX-B'):
        assert v['geo']==('denied' if k.endswith('-2') else 'prompt'),(k,v['geo'])
    if k.startswith('/CMX'):
        assert all(a<=b for a,b in zip(v['window'],v['available']+v['screen'])),k
        assert not any('外窗' in issue or '可视区' in issue for issue in v['issues']),k
        if not k.endswith('-2'):
            assert v['zone']=='Asia/Tokyo',k
print('PASS 15 launches, permission, window size, page/worker, header, repeated locale fallback')

