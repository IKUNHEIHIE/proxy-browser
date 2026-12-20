using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Linq;

class Policy20 {
    static void Check(bool value,string label){
        if(!value)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    static void Reject(Action a,string label){
        try{a();}catch{Console.WriteLine("PASS rejected "+label);return;}
        throw new Exception("accepted "+label);
    }
    sealed class Site : IDisposable {
        readonly TcpListener listener=new TcpListener(IPAddress.Loopback,0);
        public int port,hits;
        public volatile bool dnt;
        public string body="ok";
        public Site(){
            listener.Start();port=((IPEndPoint)listener.LocalEndpoint).Port;
            new Thread(()=>{
                try{while(true){
                    var c=listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_=>{
                        using(c)try{
                            c.ReceiveTimeout=5000;
                            var s=c.GetStream();var reader=new StreamReader(s,Encoding.ASCII);
                            string request=reader.ReadLine(),line;
                            if(String.IsNullOrEmpty(request))return;
                            Interlocked.Increment(ref hits);
                            while(!String.IsNullOrEmpty(line=reader.ReadLine()))
                                if(line.Equals("DNT: 1",StringComparison.OrdinalIgnoreCase))dnt=true;
                            var content=request.Contains(" /test ")?body:"ok";
                            var data=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"+content);
                            s.Write(data,0,data.Length);
                        }catch(IOException){}
                    });
                }}catch(SocketException){}catch(ObjectDisposedException){}
            }){IsBackground=true}.Start();
        }
        public void Dispose(){listener.Stop();}
    }
    const string Fixture=@"<!doctype html><script>
       async function sample(){
         const read=async url=>{try{return await (await fetch(url)).text()}catch{return 'deny'}};
         const host='http://127.0.0.1:';
         const gpu=navigator.gpu?!!(await navigator.gpu.requestAdapter()):false;
         return [await read(host+'ALLOW/open'),await read(host+'DENY/private'),await read('http://localhost:DENY/private'),gpu,navigator.hardwareConcurrency,navigator.deviceMemory].join(',');
       }
       const worker=new Worker(URL.createObjectURL(new Blob(['('+sample.toString()+')().then(x=>postMessage(x))'],{type:'text/javascript'})));
       worker.onmessage=async e=>{
         const gl=!!document.createElement('canvas').getContext('webgl');
         document.title='Check20|'+await sample()+'|'+e.data+'|'+navigator.doNotTrack+'|gl='+gl+'|END'
       }
    </script>";
    static void Test(string root,string key){
        using(var yes=new Site())using(var no=new Site()){
            yes.body=Fixture.Replace("ALLOW",yes.port.ToString()).Replace("DENY",no.port.ToString());
            var profile=new Profile{engine=key,id=Guid.NewGuid().ToString("N"),name="test",portGuard=true,canvasFrames=true,
                noWebGPU=true,portAllow="80,443,"+yes.port,dnt="on",launchOptions="--disable-notifications"};
            if(Engines.IsFingerprint(key))profile.seed=128;
            if(key==Engines.FpKey){profile.cpu="native";profile.ram="4";}
            profile.Check(new Data());
            for(int pass=0;pass<2;pass++){
            if(pass==1){
                yes.hits=no.hits=0;yes.dnt=false;
                profile.dnt="off";profile.preferGPU=true;profile.canvasFrames=false;
                if(key==Engines.FpKey){profile.cpu="6";profile.ram="native";}
            }
            using(var b=new Browser(profile,null,root,"http://127.0.0.1:"+yes.port+"/test")){
                try{
                    string title="";
                    for(int n=0;n<90&&b.Alive;n++){
                        Thread.Sleep(130);b.proc.Refresh();title=b.proc.MainWindowTitle;
                        if(title.Contains("|END"))break;
                    }
                    Console.WriteLine(key+" "+title+" allowed="+yes.hits+" denied="+no.hits+" dnt="+yes.dnt);
                    var fields=title.Split('|');
                    Check(fields.Length>=6&&fields[1]==fields[2]&&fields[1].StartsWith("ok,deny,deny,false,")&&no.hits==0&&yes.hits>=3,"page and worker port exceptions and WebGPU");
                    Check(yes.dnt==(pass==0)&&(fields[3]=="1")==yes.dnt,"DNT header and navigator");
                    Check(fields[4]=="gl=true","WebGL retained");
                    SpinWait.SpinUntil(()=>b.location.gpuState!="等待内核报告",5000);
                    Check(b.location.gpuState.StartsWith("GPU"),"GPU service report "+b.location.gpuState);
                    if(key==Engines.FpKey){
                        if(pass==0)Check(fields[1].EndsWith(","+Environment.ProcessorCount+",4"),"native CPU and custom RAM");
                        else Check(fields[1].Split(',')[4]=="6"&&Int32.Parse(fields[1].Split(',')[5])>0,"custom CPU and native RAM");
                    }
                }finally{if(b.Alive)b.Close();b.proc.WaitForExit(6000);}
            }
            }
        }
    }
    static void Report(string root){
        string marker="document.body.dataset.worker=worker?'ready':'missing'";
        string html=File.ReadAllText("src/inspect.html").Replace(marker,
            "document.title='Policy20|'+fail+'|'+!!worker+'|'+webgpuOff+'|'+diagnostics.guard+'|'+worker?.adapter?.state+'|END'");
        File.WriteAllText(Path.Combine(root,"inspect.html"),html);
        var profile=new Profile{id=Guid.NewGuid().ToString("N"),engine=Engines.FpKey,seed=128,
            cpu="native",ram="native",dnt="on",noWebGPU=true,portGuard=true,preferGPU=true,canvasFrames=true};
        using(var browser=new Browser(profile,null,root,null,true)){
            try{
                string title="";
                for(int i=0;i<100&&browser.Alive;i++){
                    Thread.Sleep(120);browser.proc.Refresh();title=browser.proc.MainWindowTitle;
                    if(title.Contains("|END"))break;
                }
                Check(title.StartsWith("Policy20|0|true|true|true|"),"native controls reported "+title);
            }finally{if(browser.Alive)browser.Close();browser.proc.WaitForExit(6000);}
        }
    }
    static void Validate(string root){
        foreach(var bad in new[]{"--no-sandbox","--user-data-dir=test","--disable-notifications --disable-web-security",
            "--proxy-server=localhost","--remote-debugging-port=9222","--disable-extensions\n--disable-extensions"})
            Reject(()=>Browser.Arguments(new Profile{launchOptions=bad},root,null),"unsafe option");
        foreach(var port in new[]{"-1","0","65536","1-80","80,80","*"})
            Reject(()=>new Profile{portGuard=true,portAllow=port}.CheckRoute(),"invalid port");
        var old=new Profile();
        Check(!Browser.Arguments(old,root,null).Contains("WebGPUService")&&!old.portGuard&&old.dnt=="","legacy controls unchanged");
        var dir=Path.Combine(root,"prefs");
        Directory.CreateDirectory(Path.Combine(dir,"Default"));
        string path=Path.Combine(dir,"Default","Preferences");
        const string original="{\"data\":{\"value\":1234567890123456789},\"other\":true}";
        File.WriteAllText(path,original);
        EnvironmentPolicy.Tracking(dir,"on");
        EnvironmentPolicy.Tracking(dir,"off");
        EnvironmentPolicy.Tracking(dir,"");
        Check(File.ReadAllText(path)==original,"default restores absent preference without changing other data");
        string previous="{\"enable_do_not_track\":true,\"items\":[1,2]}";
        File.WriteAllText(path,previous);
        EnvironmentPolicy.Tracking(dir,"off");
        EnvironmentPolicy.Tracking(dir,"");
        Check(File.ReadAllText(path)==previous,"restore explicit prior DNT preference");
        File.WriteAllText(path,"{");
        Reject(()=>EnvironmentPolicy.Tracking(dir,"on"),"corrupt preferences");
        Check(File.ReadAllText(path)=="{","preserve broken preference file");
    }
    static int Main(string[] args){
        try{
            string root=Path.GetFullPath(".work/policy20-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Validate(root);
            foreach(string key in args.Length==0?new[]{"Chrome",Engines.FpKey}:args)
                Test(root,key=="CMX"?Engines.FpKey:key);
            if(args.Length==0)Report(root);
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
