using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

class LocaleTest {
    const string Tokyo="{\"success\":true,\"country_code\":\"JP\",\"timezone\":{\"id\":\"Asia/Tokyo\"}}";
    const string Paris="{\"success\":true,\"country_code\":\"FR\",\"timezone\":{\"id\":\"Europe/Paris\"}}";
    static void Assert(bool ok,string name){if(!ok)throw new Exception(name);}
    static Profile Example(){
        return new Profile{name="Local test",id=Guid.NewGuid().ToString("N"),engine=Engines.FpKey,seed=12345,
            lang="en-GB",timezone="Europe/London",ipLang=true,ipZone=true};
    }
    static void VerifyLogic(){
        var p=Example();
        p.Check(new Data());
        var json=new JavaScriptSerializer();
        string saved=json.Serialize(p);
        SessionLocale session;
        int calls=0;
        var jp=LocalePolicy.Resolve(p,()=>{calls++;return Tokyo;},out session);
        Assert(jp.lang=="ja-JP"&&jp.timezone=="Asia/Tokyo"&&session.warning==""&&calls==1,"both auto");
        var fr=LocalePolicy.Resolve(p,()=>Paris,out session);
        Assert(fr.lang=="fr-FR"&&fr.timezone=="Europe/Paris"&&jp.lang=="ja-JP"&&json.Serialize(p)==saved,"next launch");
        var args=Browser.Arguments(jp,"test",null);
        Assert(args.Contains("--lang=ja-JP")&&args.Contains("--fingerprint-timezone=Asia/Tokyo")&&
            args.Contains("--accept-lang=ja-JP")&&args.Contains("--fingerprint-locale=ja-JP"),"launch options");
        foreach(var raw in new[]{"{}","null","invalid",new string('x',9000),Tokyo.Replace("true","false"),
            Tokyo.Replace("JP","XX").Replace("Asia/Tokyo","Asia/Tokyo --bad")}){
            var fallback=LocalePolicy.Resolve(p,()=>raw,out session);
            Assert(fallback.lang==p.lang&&fallback.timezone==p.timezone&&session.warning.Length>0,"invalid response");
        }
        var partial=LocalePolicy.Resolve(p,()=>Tokyo.Replace("Asia/Tokyo","Not/Real"),out session);
        Assert(partial.lang=="ja-JP"&&partial.timezone==p.timezone&&session.warning.StartsWith("时区"),"partial result");
        var failed=LocalePolicy.Resolve(p,()=>{throw new TimeoutException("private");},out session);
        Assert(failed.lang==p.lang&&session.warning!=""&&!session.warning.Contains("private"),"failure");
        p.ipLang=false;
        var single=LocalePolicy.Resolve(p,()=>Tokyo,out session);
        Assert(single.lang=="en-GB"&&single.timezone=="Asia/Tokyo","manual language");
        p.ipLang=true;p.ipZone=false;
        single=LocalePolicy.Resolve(p,()=>Tokyo,out session);
        Assert(single.lang=="ja-JP"&&single.timezone=="Europe/London","manual time zone");
        p.ipLang=false;
        LocalePolicy.Resolve(p,()=>{calls++;return Tokyo;},out session);
        Assert(calls==1&&session==null,"manual skips lookup");
        var old=json.Deserialize<Profile>("{\"lang\":\"de-DE\"}");
        Assert(!old.ipLang&&!old.ipZone,"legacy");
        bool rejected=false;
        try{new Profile{name="test",engine="Chrome",ipZone=true}.Check(new Data());}catch{rejected=true;}
        Assert(rejected,"unsupported zone");
        rejected=false;
        try{LocalePolicy.Request(new Profile{proxy="unavailable"},null);}catch(IOException){rejected=true;}
        Assert(rejected,"missing proxy");
        foreach(string network in new[]{"direct","system"}){
            var locked=Example();locked.requireProxy=true;locked.network=network;
            rejected=false;
            try{locked.Check(new Data());}catch(Exception e){rejected=e.Message.Contains("仅限绑定代理");}
            Assert(rejected,"locked profile requires node");
            rejected=false;
            try{LocalePolicy.Request(locked,null);}catch{rejected=true;}
            Assert(rejected,"no lookup without bound node");
        }
        Console.WriteLine("PASS locale policies, independent overrides, new exit, failure, manual, legacy and validation");
    }
    static void ProxyFailure(){
        // This fixture accepts only the SOCKS request, then rejects it without making a connection.
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try{
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            var task=Task.Run(()=>{
                using(var sock=listener.AcceptTcpClient()){
                    sock.ReceiveTimeout=4000;
                    var stream=sock.GetStream();
                    using(var reader=new BinaryReader(stream)){
                        Assert(reader.ReadByte()==5,"SOCKS version");
                        reader.ReadBytes(reader.ReadByte());
                        stream.Write(new byte[]{5,0},0,2);
                        Assert(reader.ReadBytes(4).SequenceEqual(new byte[]{5,1,0,3}),"proxy DNS");
                        string host=Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
                        Assert(host=="ipwho.is"&&reader.ReadByte()==1&&reader.ReadByte()==187,"HTTPS destination");
                        stream.Write(new byte[]{5,5,0,1,0,0,0,0,0,0},0,10);
                    }
                }
            });
            SessionLocale status;
            var value=LocalePolicy.Resolve(Example(),()=>LocalePolicy.ProxyLookup(port),out status);
            Assert(task.Wait(6500)&&status.warning!=""&&value.lang=="en-GB","rejected proxy");
            Console.WriteLine("PASS SOCKS hostname and port, proxy refusal preserves original values");
        }finally{listener.Stop();}
    }
    static void Desktop(string dir,Profile p,bool online){
        using(var b=new Browser(p,null,dir,null,true)){
            try{
                if(online)Assert(b.locale!=null&&b.locale.warning=="","system lookup failed");
                string lang=online?b.locale.lang:p.lang,zone=online?b.locale.timezone:p.timezone;
                for(int i=0;i<90&&b.Alive;i++){
                    Thread.Sleep(180);b.proc.Refresh();
                    string title=b.proc.MainWindowTitle;
                    if(!title.StartsWith("Locale|"))continue;
                    string expected="Locale|"+lang+"|"+lang+"|"+zone+"|"+zone+"|";
                    Assert(title.StartsWith(expected),online?"online readout mismatch":"local readout mismatch: "+title);
                    Console.WriteLine("PASS "+(online?"system HTTPS lookup":"synthetic "+lang)+" matches page and worker");
                    return;
                }
                throw new Exception("readout timeout");
            }finally{b.Close();b.proc.WaitForExit(6000);}
        }
    }
    static void BrokenRoute(string dir){
        var ws=new Workspace(dir);
        var json=new JavaScriptSerializer();
        var p=Example();p.id="";p.seed=0;p.requireProxy=true;
        ws.Dispatch(json.Serialize(new{op="save",profile=p,link="socks5://127.0.0.1:1",nodeName="closed"}));
        var id=ws.data.profiles.Single().id;
        var result=ws.Dispatch(json.Serialize(new{op="inspect",id}));
        System.Threading.SpinWait.SpinUntil(()=>{lock(ws)return ws.running.ContainsKey(id)||!ws.HasWork;},30000);
        result=ws.Dispatch("{\"op\":\"live\"}");
        Assert(ws.running.ContainsKey(id),"missing process for closed upstream");
        var b=ws.running[id];
        try{
            Assert(b.core!=null&&b.core.Alive&&result.Contains("定位失败")&&b.locale.warning!="","Xray failure warning");
            Assert(ws.Dispatch("{\"op\":\"state\"}").Contains("定位失败"),"session state");
            var persisted=new Workspace(dir).data.profiles.Single();
            Assert(persisted.ipLang&&persisted.ipZone&&persisted.lang==p.lang&&persisted.timezone==p.timezone,
                "fallback persisted unchanged");
            for(int i=0;i<90&&b.Alive;i++){
                Thread.Sleep(180);b.proc.Refresh();
                if(!b.proc.MainWindowTitle.StartsWith("Locale|"))continue;
                Assert(b.proc.MainWindowTitle.StartsWith("Locale|en-GB|en-GB|Europe/London|Europe/London|"),"fallback readouts");
                Console.WriteLine("PASS bound Xray failure, warning, saved preferences and page/worker fallback");
                return;
            }
            throw new Exception("no fallback page");
        }finally{b.Close();b.proc.WaitForExit(6000);ws.Reap();System.Threading.SpinWait.SpinUntil(()=>!ws.HasWork,30000);}
    }
    static int Main(string[] args){
        try{
            VerifyLogic();ProxyFailure();
            if(!args.Contains("--desktop")&&!args.Contains("--system"))return 0;
            string dir=Path.GetFullPath(".work/locale-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string marker="document.body.dataset.worker=worker?'ready':'missing'";
            string html=File.ReadAllText("src/inspect.html");
            Assert(html.Contains(marker),"report hook");
            File.WriteAllText(Path.Combine(dir,"inspect.html"),html.Replace(marker,
                "document.title=['Locale',main.lang,worker?.lang,main.zone,worker?.zone,'END'].join('|')"),new UTF8Encoding(false));
            var p=Example();
            if(args.Contains("--system")){
                p.network="system";
                Desktop(dir,p,true);
            }else{
                SessionLocale session;
                Desktop(dir,LocalePolicy.Resolve(p,()=>Tokyo,out session),false);
                Desktop(dir,LocalePolicy.Resolve(p,()=>Paris,out session),false);
                string offline=Path.Combine(dir,"route");
                Directory.CreateDirectory(offline);
                File.Copy(Path.Combine(dir,"inspect.html"),Path.Combine(offline,"inspect.html"));
                BrokenRoute(offline);
            }
            return 0;
        }catch(Exception ex){Console.WriteLine("FAIL "+ex.Message);return 1;}
    }
}
