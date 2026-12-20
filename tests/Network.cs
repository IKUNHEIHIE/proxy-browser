using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Workspace {
    internal void Fixtures(string a,string b){
        Action<bool,string> check=NetworkTest.Check;
        var first=BeginSample(a);
        var r=new NetworkReading{v4="8.8.8.8",v6="2606:4700:4700::1111",time="t1"};
        RecordSample(a,first,r);
        check(first.changed=="","first sample quiet");
        var second=BeginSample(a);
        RecordSample(a,second,new NetworkReading{error="timeout"});
        check(second.changed==""&&exits[a].time4=="t1","timeout preserves baseline");
        var third=BeginSample(a);
        RecordSample(a,third,new NetworkReading{v4="1.1.1.1",time="t2"});
        check(third.changed.Contains("8.8.8.8")&&third.changed.Contains("1.1.1.1")&&!third.changed.Contains("IPv6")&&exits[a].time6=="t1","per-family comparison and IPv6 retained");
        var other=BeginSample(b);
        RecordSample(b,other,new NetworkReading{v4="1.1.1.1",time="t3"});
        Compare(new[]{a,b});
        check(third.duplicates.Length==1&&other.duplicates.Length==1,"symmetric duplicate warning");
        Compare(new[]{a});
        check(third.duplicates.Length==0&&third.historical.Length==1,"history distinct from live");
        RecordSample(b,other,new NetworkReading{v4="9.9.9.9",time="t4"});
        Compare(new[]{a,b});
        check(third.duplicates.Length==0&&other.duplicates.Length==0,"duplicate cleared");
        check(!File.ReadAllText(Path.Combine(root,"workspace.json")).Contains("1.1.1.1"),"encrypted baseline");
        var reloaded=new Workspace(root);
        var again=reloaded.BeginSample(a);
        reloaded.RecordSample(a,again,new NetworkReading{v6="2001:4860:4860::8888",time="t5"});
        check(again.changed.Contains("IPv6")&&again.previous.time4=="t2","reopen detects IPv6 change");
        reloaded.ClearNetwork();
        check(new Workspace(root).exits.Count==0,"clear recorded addresses");
    }
    internal void StartReal(string id){
        var state=BeginSample(id);
        RecordSample(id,state,new NetworkReading{v4="8.8.4.4",v6="2606:4700:4700::1001",time="t0"});
        reports.Clear();
    }
    internal bool Measured(string id){
        lock(this)return reports.ContainsKey(id)&&!reports[id].pending&&reports[id].changed!="";
    }
}
class NetworkTest {
    public static void Check(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("PASS "+what);}
    static void Offline(string dir){
        var js=new JavaScriptSerializer();
        var w=new Workspace(dir);
        var defaults=w.data.networkOptions;
        Check(defaults.enabled&&defaults.dns&&defaults.rtc&&defaults.interval==0,"new workspace enables DNS and WebRTC only alongside exit check");
        File.WriteAllText(Path.Combine(dir,"workspace.json"),js.Serialize(new{profiles=new object[0],nodes=new object[0],groups=new string[0],seq=0}));
        w=new Workspace(dir);
        Check(w.data.networkOptions.dns&&w.data.networkOptions.rtc,"legacy workspace inherits new defaults");
        Func<object,string> send=q=>w.Dispatch(js.Serialize(q));
        send(new{op="add",items=new[]{new{name="a"},new{name="b"}}});
        w.Fixtures(w.data.profiles[0].id,w.data.profiles[1].id);
        Check(NetworkReading.Address("192.168.0.1",4)==""&&NetworkReading.Address("127.1",4)==""&&NetworkReading.Address("::1",6)==""&&
            NetworkReading.Address("1.1.1.1",6)==""&&NetworkReading.Address("2606:4700:4700:0:0:0:0:1111",6)=="2606:4700:4700::1111","strict IP family and IPv6 normalization");
        var r=new NetworkReading();
        r.Read(js.Deserialize<Map>(@"{""v4"":""1.1.1.1"",""v6"":"""",""candidates"":{""items"":[""test.local"",""10.0.0.1"",""1.1.1.1""],""state"":""complete""}}"));
        Check(r.rtcMismatch&&r.candidates.Length==2,"WebRTC detects extra literal address, excludes mDNS");
        var report=js.Deserialize<Map>(@"{""lookups"":12,""verdict"":{""status"":""split""},""resolvers"":[{""ip"":""1.1.1.1"",""role"":""resolver"",""ecsIsClient"":true},{""ip"":""9.9.9.9"",""role"":""observer""}]}");
        r.Dns(report,12);
        Check(r.dns=="split"&&r.clientSubnet&&r.resolvers.Length==1,"DNS split, ECS, observer excluded");
        report["lookups"]=3;((Map)report["verdict"])["status"]="no_leak";r.Dns(report,12);
        Check(r.dns=="unknown","partial DNS never passes");
        w=new Workspace(dir);
        send(new{op="node",link="socks5://127.0.0.1:1",name="dead"});
        w.TickHealth(DateTime.UtcNow.AddDays(1));
        Check(!w.Checking,"default scheduler off");
        send(new{op="configureNetwork",settings=new{enabled=true,dns=false,rtc=false,interval=5}});
        w.TickHealth(DateTime.UtcNow);
        Check(!w.Checking,"timer waits");
        w.TickHealth(DateTime.UtcNow.AddMinutes(6),false);
        Check(!w.Checking,"timer paused while workbench closed");
        w.TickHealth(DateTime.UtcNow.AddMinutes(6));
        w.TickHealth(DateTime.UtcNow.AddMinutes(6));
        Check(SpinWait.SpinUntil(()=>!w.Checking,30000)&&w.data.nodes[0].checks.Count==1&&!w.data.nodes[0].checks[0].ok,"scheduled check failure persisted once");
        var saved=new Workspace(dir).data.networkOptions;
        Check(saved.interval==5,"schedule survives restart");
        Check(!saved.dns&&!saved.rtc,"explicit DNS and WebRTC opt-outs survive restart");
    }
    static void ProxyFailure(string dir){
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var seen=new HashSet<string>();
        var task=new Thread(()=>{
            try{
                while(true){
                    var client=server.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_=>{
                        using(client)try{
                            client.ReceiveTimeout=3000;
                            var stream=client.GetStream();
                            var input=new BinaryReader(stream);
                            if(input.ReadByte()!=5)return;
                            input.ReadBytes(input.ReadByte());
                            stream.Write(new byte[]{5,0},0,2);
                            var header=input.ReadBytes(4);
                            if(header.Length==4&&header[3]==3){
                                string name=System.Text.Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte()));
                                input.ReadBytes(2);
                                lock(seen)seen.Add(name);
                            }
                            stream.Write(new byte[]{5,5,0,1,0,0,0,0,0,0},0,10);
                        }catch(IOException){}
                    });
                }
            }catch(SocketException){}catch(ObjectDisposedException){}
        }){IsBackground=true};
        task.Start();
        try{
            var node=new Node{id=Guid.NewGuid().ToString("N")};
            node.Set("socks5://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port);
            var f=new Profile{id=Guid.NewGuid().ToString("N"),name="Blocked",engine=Engines.FpKey,seed=34567,proxy=node.id,requireProxy=true,start="blank"};
            using(var b=new Browser(f,node,dir,"about:blank",false,true)){
                try{
                    var r=b.location.Measure(true,false);
                    lock(seen){
                        Check(seen.Contains("api.ipify.org")&&seen.Contains("api6.ipify.org"),"IPv4 + IPv6 queries observed on the assigned SOCKS route");
                        Check(seen.Contains("dnsleak.dev"),"DNS control request uses assigned route");
                    }
                    Check(r.v4==""&&r.v6==""&&r.dns=="unknown"&&r.error!="","no direct fallback on upstream failure");
                }finally{Browser.StopFailed(b.proc);}
            }
        }finally{server.Stop();task.Join(2000);}
    }
    static void Integration(string dir){
        var w=new Workspace(dir);var js=new JavaScriptSerializer();
        Func<object,string> send=q=>w.Dispatch(js.Serialize(q));
        send(new{op="save",profile=new{name="Network",start="blank",network="system"}});
        string id=w.data.profiles[0].id;
        w.StartReal(id);
        w=new Workspace(dir);
        int alerts=0;
        w.WarnChange=message=>Interlocked.Increment(ref alerts);
        send(new{op="open",id});
        try{
            Check(SpinWait.SpinUntil(()=>w.Measured(id)&&alerts==1,30000),"launch reads real browser egress and raises one change alert");
            send(new{op="checkNetwork",id});
            Check(SpinWait.SpinUntil(()=>w.Measured(id),25000),"manual browser refresh");
        }finally{
            lock(w)if(w.running.ContainsKey(id))Browser.StopFailed(w.running[id].proc);
            w.Reap();
            SpinWait.SpinUntil(()=>!w.HasWork,20000);
        }
    }
    static int Main(string[] args){
        try{
            var dir=Path.GetFullPath(Path.Combine(".work","network-"+Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(dir);
            if(args.Length==0)Offline(dir);
            else if(args[0]=="proxy")ProxyFailure(dir);
            else if(args[0]=="integration")Integration(dir);
            else if(args[0]=="online"){
                var f=new Profile{id=Guid.NewGuid().ToString("N"),name="Test",engine=args.Length>1?args[1]:Engines.FpKey,seed=args.Length>1?0:34567,network=args.Length>2?"direct":"system",start="blank"};
                using(var b=new Browser(f,null,dir,"about:blank",false,true)){
                    try{
                        var r=b.location.Measure(true,true);
                        Console.WriteLine("v4 "+(r.v4!="")+" v6 "+(r.v6!="")+" rtc "+r.rtc+" dns "+r.dns+" answers "+r.lookups+"/"+r.requested+" resolvers "+r.resolvers.Length+" error "+r.error);
                        Check(b.Alive,"browser stays open");
                        Check(r.v4!=""||r.v6!="","browser egress");
                    }finally{Browser.StopFailed(b.proc);}
                }
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
