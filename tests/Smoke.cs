using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
class Smoke {
    static JavaScriptSerializer js=new JavaScriptSerializer();
    static void Assert(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("PASS "+what);}
    static void Reject(Action a,string what){try{a();}catch{Assert(true,what);return;}throw new Exception("expected rejection "+what);}
    static string Visit(string dir,Profile f,Core core,string test){
        bool control=test.StartsWith("http://127.0.0.1:");
        // Only this test routes loopback through the fixed proxy to simulate an external destination.
        var args=Browser.Arguments(f,dir,core).Replace(" --new-window","").Replace("msEdgeFirstRunExperience","msEdgeFirstRunExperience,HttpsUpgrades")+
            " --headless --disable-gpu --disable-extensions --timeout=7000 "+
            (control&&core!=null?"--proxy-bypass-list=\"<-loopback>\" --log-net-log=\""+dir+".json\" ":"")+"--dump-dom "+(control?test:"http://islet.test:8123/"+test);
        var info=new ProcessStartInfo(Engines.PathFor(f.engine),args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using(var proc=Process.Start(info)){
            if(core!=null&&core.Alive)core.Bind(proc);
            var err=proc.StandardError.ReadToEndAsync();var output=proc.StandardOutput.ReadToEndAsync();
            if(!proc.WaitForExit(20000)){proc.Kill();Console.WriteLine(err.Result.Substring(0,Math.Min(600,err.Result.Length)));throw new Exception("browser timeout");}
            if(!control&&!output.Result.Contains("<output>"))Console.WriteLine("Exit "+proc.ExitCode+" / "+err.Result.Substring(0,Math.Min(900,err.Result.Length)));
            if(control)Console.WriteLine("Control browser exit "+proc.ExitCode+" / DOM length "+output.Result.Length);
            return output.Result;
        }
    }
    static void Fetch(Core core,string label){
            core.Bind(Process.GetCurrentProcess());
            using(var client=new System.Net.Sockets.TcpClient("127.0.0.1",core.port)){
                client.ReceiveTimeout=8000;
                var s=client.GetStream();
                byte[] hello={5,1,0,5,1,0,3,10,105,115,108,101,116,46,116,101,115,116,31,187};
                s.Write(hello,0,3);
                Assert(s.ReadByte()==5&&s.ReadByte()==0,"SOCKS greeting");
                s.Write(hello,3,hello.Length-3);
                for(int i=0;i<10;i++)if(s.ReadByte()<0)throw new Exception("SOCKS EOF");
                var request=Encoding.ASCII.GetBytes("GET /A HTTP/1.0\r\nHost: islet.test\r\n\r\n");
                s.Write(request,0,request.Length);
                var line=new StreamReader(s).ReadLine();
                Assert(line!=null && line.Contains("200"),"end-to-end "+label+" to fixture");
            }
    }
    static int Main(string[] args){
        try { Run(args);return 0; }
        catch(Exception e){Console.WriteLine(e.GetBaseException().ToString());return 1;}
    }
    static void Run(string[] args){
        Core.Inspect();Console.WriteLine(Core.Version);
        string dir=args[0],link=Console.ReadLine();
        var extra=new[]{Console.ReadLine(),Console.ReadLine()};
        var w=new Workspace(dir);w.data.networkOptions.enabled=false;
        Func<object,string> send=o=>w.Dispatch(js.Serialize(o));
        send(new{op="node",name="LOCAL",link});
        var n=w.data.nodes.First();
        Assert(n.Link()==link && !File.ReadAllText(Path.Combine(dir,"workspace.json")).Contains(link.Split('@')[0]) && !send(new{op="state"}).Contains(n.secret),"DPAPI roundtrip and redaction");
        send(new{op="check",id=n.id});
        Reject(()=>send(new{op="node",link}),"duplicate rejection");
        Reject(()=>new Route("vless://bad@example.org:443?security=reality"),"invalid link");
        foreach(string v in new[]{"socks5://user:pass@127.0.0.1:1080","http://127.0.0.1:8080","trojan://fake@example.org:443?security=tls&type=ws&path=%2Fdemo","vless://72d52229-de34-46ee-b46e-3676237368c9@example.org:443?security=tls&type=grpc&serviceName=demo"}){
            Core.Validate(new Route(v));
        }
        Assert(true,"SOCKS5 HTTP Trojan/WS VLESS/gRPC configs");
        send(new{op="add",items=new[]{new {name="A",proxy=n.id,group="dev"},new{name="B",proxy=n.id,group="dev"}}});
        var a=w.data.profiles.First();
        Reject(()=>Browser.Arguments(a,dir,null),"bound node requires core");
        Reject(()=>send(new{op="save",profile=new{name="Invalid",network="bad"}}),"invalid network rejected");
        Assert(Browser.Arguments(js.Deserialize<Profile>("{}"),dir,null).Contains("--no-proxy-server"),"legacy direct setting");
        Assert(!Browser.Arguments(new Profile{network="system"},dir,null).Contains("proxy-server"),"system network preference");
        Reject(()=>send(new{op="save",profile=new{name="invalid",urls="file:///C:/Windows"}}),"untrusted URL rejected");
        Reject(()=>send(new{op="removeNode",id=n.id}),"referenced proxy retained");
        send(new{op="trash",id=a.id});
        Assert(new Workspace(dir).data.profiles.First().trash,"trash persistence");
        send(new{op="restore",id=a.id});
        send(new{op="move",id=a.id,group=""});
        Assert(!w.data.profiles.First().trash && w.data.profiles.First().group=="","restore and move");
        Reject(()=>send(new{op="save",profile=new{name="Bad",engine="CFT 999.1.2.3"}}),"missing version rejected");
        Reject(()=>send(new{op="save",profile=new{id=a.id,name="Switch",engine="Edge"}}),"engine change refused");
        string inline="socks5://127.0.0.1:1082";
        Reject(()=>send(new{op="save",profile=new{urls="file:///bad"},link=inline}),"invalid page with inline proxy");
        Assert(w.data.nodes.Count==1&&w.data.profiles.Count==2,"atomic rollback");
        send(new{op="save",profile=new{platform="QA",alias="tester",mute=true,start="inspect"},link=inline});
        var newly=new Workspace(dir).data;
        Assert(newly.profiles[0].proxy==newly.nodes.Last().id&&newly.profiles[0].name.EndsWith("3")&&newly.profiles[0].mute&&newly.profiles[0].platform=="QA","new profile auto-name and inline proxy");
        if(args.Contains("--pinned"))a.engine=Engines.List().First(x=>x.key.StartsWith("CFT ")).key;
        if(args.Contains("--chromix")){a.engine=Engines.FpKey;a.seed=12345;}
        if(args.Contains("--edge"))a.engine="Edge";
        Console.WriteLine("Selected "+a.engine);
        a.lang="en-US";a.size="1280,720";a.noGL=true;
        if(args.Contains("--desktop")){
            foreach(string engine in Engines.List().Select(c=>c.key)){
                send(new{op="save",profile=new{name="Desktop "+engine,engine,proxy=n.id,urls="http://islet.test:8123/A"}});
                var sample=w.data.profiles.First();
                Console.WriteLine(send(new{op="open",id=sample.id}));
                System.Threading.SpinWait.SpinUntil(()=>{lock(w)return w.running.ContainsKey(sample.id)||!w.HasWork;},30000);
                Assert(w.running.ContainsKey(sample.id),"desktop "+engine+" is tracked");
                var browser=w.running[sample.id];
                try{
                    System.Threading.Thread.Sleep(4000);
                    Assert(browser.Alive&&browser.core.Alive,"desktop "+engine+" and Xray");
                    send(new{op="close",id=sample.id});
                    Assert(browser.proc.WaitForExit(12000),"desktop "+engine+" graceful close");
                    w.Reap();System.Threading.SpinWait.SpinUntil(()=>!w.HasWork,30000);
                    Assert(!browser.core.Alive&&!w.running.ContainsKey(sample.id),"Xray cleanup "+engine);
                }finally{
                    if(w.running.ContainsKey(sample.id)){
                        if(browser.Alive)browser.Close();
                        browser.Dispose();
                    }
                }
            }
            return;
        }
        using(var core=new Core(new Route(n.Link()))){
            using(var outsider=new System.Net.Sockets.TcpClient("127.0.0.1",core.port)){
                outsider.ReceiveTimeout=1500;
                var raw=outsider.GetStream();
                bool denied=false;
                try{raw.Write(new byte[]{5,1,0},0,3);denied=raw.ReadByte()==-1;}catch(IOException){denied=true;}
                Assert(denied,"unregistered local process denied");
            }
            Fetch(core,"REALITY");
            foreach(var rawLink in extra){
                var route=new Route(rawLink);
                Core.Validate(route);
                using(var other=new Core(route)){
                    Assert(other.port!=core.port&&core.Alive,"independent simultaneous listeners");
                    Fetch(other,route.kind);
                }
            }
            using(var isolated=new Core(new Route(extra[1]))){
                var left=System.Threading.Tasks.Task.Run(()=>Visit(Path.Combine(dir,"left"),a,core,"A"));
                var right=System.Threading.Tasks.Task.Run(()=>Visit(Path.Combine(dir,"right"),a,isolated,"B"));
                System.Threading.Tasks.Task.WaitAll(left,right);
                Assert(left.Result.Contains("content=\"primary\"")&&right.Result.Contains("content=\"secondary\""),"simultaneous browser sessions use distinct upstreams");
            }
            string one=Path.Combine(dir,"one"),two=Path.Combine(dir,"two");
            foreach(var x in new[]{new[]{one,"A","empty|empty"},new[]{two,"B","empty|empty"},new[]{one,"C","A|A"},new[]{two,"D","B|B"}}){
                string dom=Visit(x[0],a,core,x[1]);
                if(!dom.Contains("<output>"+x[2]+"</output>")){
                    Console.WriteLine(dom.Substring(0,Math.Min(dom.Length,220)));throw new Exception("wrong response "+x[1]);
                }
                Assert(true,"REALITY + "+a.engine+" same-origin localStorage & cookie "+x[1]);
                if(x[1]=="A")Console.WriteLine(dom.Substring(dom.IndexOf("<output>"),Math.Min(160,dom.Length-dom.IndexOf("<output>"))));
            }
            var target="http://127.0.0.1:"+args[1]+"/control";
            Assert(Visit(Path.Combine(dir,"direct"),new Profile{engine=a.engine,seed=a.seed},null,target).Contains("<output>direct</output>"),"reachable direct control");
            core.Dispose();
            var failed=Visit(Path.Combine(dir,"offline"),a,core,target);
            var log=File.ReadAllText(Path.Combine(dir,"offline.json"));
            var errors=System.Text.RegularExpressions.Regex.Matches(log,"\"net_error\":\\s*(-\\d+)").Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Groups[1].Value).Distinct().ToArray();
            Console.WriteLine("Network failures "+String.Join(",",errors));
            Assert(!failed.Contains("<output>direct</output>")&&log.Contains(target)&&log.Contains("127.0.0.1:"+core.port)&&errors.Contains("-130"),"stopped proxy fails navigation");
        }
    }
}
