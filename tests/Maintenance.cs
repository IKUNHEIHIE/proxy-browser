using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Web.Script.Serialization;

class Maintenance {
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Console.WriteLine("PASS "+msg);}
    static void Reject(Action a,string msg){try{a();}catch{Check(true,msg);return;}throw new Exception(msg);}
    static void Idle(Workspace w){
        if(!SpinWait.SpinUntil(()=>!w.HasWork,30000))throw new Exception("jobs stalled");
    }
    class DraftReply { public DeviceDraft[] items; }
    static void EditorTest(string root){
        Browser.Paths["Chrome"]=typeof(Maintenance).Assembly.Location;
        var w=new Workspace(root);
        var json=new JavaScriptSerializer();
        Func<object,string> send=q=>w.Dispatch(json.Serialize(q));
        var input=new Profile{name="source",launchOptions="--disable-notifications",geo="custom",latitude="10",longitude="20",accuracy="100",
            geoAllow=true,alias="sensitive-account",urls="https://private.invalid",proxy="private-id",portGuard=true,portAllow="3306",
            localName="PRIVATE",skipNetwork=true,rtcPolicy="udp",turnIp="9.9.9.9"};
        var template=new{op="saveTemplate",name="sample",profile=input};
        string response=send(template);
        Check(!response.Contains("sensitive-account")&&!response.Contains("private")&&!response.Contains("3306")&&
            !response.Contains("PRIVATE")&&!response.Contains("latitude")&&!response.Contains("9.9.9.9"),"private data excluded");
        Reject(()=>send(template),"reject duplicate template");
        var stored=new Workspace(root).data.templates.Single();
        Check(stored.portGuard&&stored.geo=="block"&&stored.rtcPolicy=="off"&&stored.skipNetwork,"persistent preferences");
        send(new{op="deleteTemplate",id=stored.id});
        Check(!new Workspace(root).data.templates.Any(),"remove saved template");
        var created=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(send(new{op="save",profile=new Profile{name="example"}}));
        Check(w.data.profiles.Single().id==(string)created["savedId"],"created id for launch");
        Reject(()=>send(new{op="routePreview",id="missing"}),"missing node never uses direct connection");
        var v4=json.Serialize(RoutePreview.Read(service=>service==ExitEndpoint.Region?
            "{\"success\":true,\"ip\":\"1.1.1.1\",\"country_code\":\"AU\",\"timezone\":{\"id\":\"Australia/Sydney\"}}":"2606:4700:4700::1111"));
        Check(v4.Contains("1.1.1.1")&&v4.Contains("Australia/Sydney")&&v4.Contains("2606:4700:4700::1111"),"two endpoint result");
        var partial=json.Serialize(RoutePreview.Read(service=>{
            if(service==ExitEndpoint.IPv6)throw new IOException();
            return "{\"success\":true,\"ip\":\"8.8.8.8\"}";
        }));
        Check(partial.Contains("8.8.8.8")&&partial.Contains("\"ipv6\":\"\""),"unknown IPv6 is not a failure");
        Reject(()=>RoutePreview.Read(service=>"{\"success\":true,\"ip\":\"127.0.0.1\"}"),"reject invalid exit");
        Check(w.data.exits.Count==0,"previews do not become browser history");
    }
    static void OfflineRoute(string root){
        Core.Inspect();
        var w=new Workspace(root);
        var json=new JavaScriptSerializer();
        Func<object,string> send=q=>w.Dispatch(json.Serialize(q));
        send(new{op="node",name="unreachable",link="socks5://127.0.0.1:1"});
        var id=w.data.nodes.Single().id;
        Reject(()=>send(new{op="routePreview",id}),"unreachable node has no preview");
        var p=new Profile{name="Offline",engine="Chrome",proxy=id,requireProxy=true,verifyRoute=true};
        send(new{op="save",profile=p});
        var saved=w.data.profiles.Single();
        send(new{op="open",id=saved.id});
        Idle(w);
        Check(w.running.Count==0&&send(new{op="live"}).Contains("未能通过节点"),"preflight blocks dead node before browser launch");
    }
    static void DraftTest(string root){
        // This test process only saves drafts. Use a local path fixture for
        // Profile.Check without installing or launching a third-party browser.
        Engines.Root=Path.Combine(root,"engines");
        Browser.Paths[Engines.FpKey]=typeof(Maintenance).Assembly.Location;
        var w=new Workspace(root);
        var json=new JavaScriptSerializer();
        Func<object,string> send=q=>w.Dispatch(json.Serialize(q));
        Func<DeviceDraft> generate=()=>json.Deserialize<DraftReply>(send(new{op="preview",count=1})).items.Single();
        var d=generate();
        Check(!File.Exists(Path.Combine(root,"workspace.json"))&&w.data.profiles.Count==0,"draft has no disk side effects");
        var p=new Profile{name="test",engine=Engines.FpKey,mac="forged",deviceName="forged"};
        var add=new{op="save",profile=p,tickets=new[]{d.key}};
        Reject(()=>send(new{op="save",profile=p,tickets=new[]{"invalid"}}),"invalid ticket refused");
        Reject(()=>send(new{op="add",items=new[]{p,p},tickets=new[]{d.key,d.key}}),"duplicate tickets refused");
        send(add);
        Reject(()=>send(add),"ticket replay refused");
        p=new Workspace(root).data.profiles.Single();
        Check(p.seed==d.seed&&p.mac==d.mac&&p.deviceName==d.deviceName&&p.history.Count==1,"seed, MAC and name persist");
        p.mac="forged";p.deviceName="forged";p.history.Clear();p.note="edit only";
        send(new{op="save",profile=p});
        Check(w.data.profiles[0].mac==d.mac&&w.data.profiles[0].history.Count==1,"metadata preserved, no extra revision");
        for(int n=0;n<11;n++){
            var next=generate();
            send(new{op="save",profile=p,rotate=true,tickets=new[]{next.key}});
            Check(w.data.profiles[0].seed==next.seed,"rotate "+n);
        }
        var saved=new Workspace(root).data.profiles[0];
        Check(saved.history.Count==10&&saved.history[0].seed==saved.seed,"ten latest revisions");
        Check(!Browser.InspectionUrl(root,saved).Contains(saved.mac)&&!Browser.Arguments(saved,root,null).Contains(saved.deviceName),"local simulation stays out of browser");
    }
    static void Desktop(string root){
        var w=new Workspace(root);
        var json=new JavaScriptSerializer();
        Func<object,string> send=q=>w.Dispatch(json.Serialize(q));
        send(new{op="add",items=Enumerable.Range(1,4).Select(i=>new{name="Local "+i,start="blank",geo="block",engine="Chrome"}).ToArray()});
        var ids=w.data.profiles.Select(p=>p.id).ToArray();
        try{
            var timer=Stopwatch.StartNew();
            string queued=send(new{op="open",ids});
            string live=send(new{op="live"});
            Check(queued.Contains("已排队 4")&&live.Contains("排队中")&&timer.ElapsedMilliseconds<1000,"queue + live response "+timer.ElapsedMilliseconds+" ms");
            Check(!send(new{op="open",ids}).Contains("已排队"),"duplicate submissions ignored");
            Reject(()=>send(new{op="trash",ids}),"cannot trash reserved profiles");
            Check(SpinWait.SpinUntil(()=>{lock(w)return w.running.Count==4;},30000),"4 browsers ready");
            Thread.Sleep(1400);
            var b=w.running[ids[0]];
            Reject(()=>send(new{op="terminate",id=ids[0],key="0"}),"stale termination refused");
            send(new{op="terminate",id=ids[0],key=b.proc.Id.ToString()});
            Check(b.proc.WaitForExit(6000),"selected process ended");
            w.Reap();
            Check(send(new{op="live"}).Contains("异常退出")&&w.running.Count==3,"abnormal exit reported, siblings remain");
            send(new{op="close",ids=ids.Skip(1).ToArray()});
            Check(SpinWait.SpinUntil(()=>{w.Reap();return !w.HasWork;},45000),"close, cleanup and drain");
            string folder=Path.Combine(root,"snapshots");
            Check(!Directory.Exists(Path.Combine(folder,ids[0]))&&ids.Skip(1).All(id=>Directory.GetFiles(Path.Combine(folder,id),"*.islet").Length==1),"clean exits only");
            string sample=ids[1];
            var marker=Path.Combine(root,"profiles",sample,"restore-marker");
            File.WriteAllText(marker,"after backup");
            var key=Path.GetFileNameWithoutExtension(Directory.GetFiles(Path.Combine(folder,sample),"*.islet").Single());
            send(new{op="recover",id=sample,key});Idle(w);
            Check(!File.Exists(marker)&&send(new{op="live"}).Contains("已恢复浏览器资料"),"actual profile restore");
            send(new{op="open",id=sample});
            Check(SpinWait.SpinUntil(()=>{lock(w)return w.running.ContainsKey(sample);},15000),"restored profile opens");
            Thread.Sleep(1000);
            send(new{op="close",id=sample});
            Check(SpinWait.SpinUntil(()=>{w.Reap();return !w.HasWork;},30000),"restored browser clean exit");
            send(new{op="save",profile=new{name="upgrade test",engine=Engines.FpKey}});
            var legacy=w.data.profiles[0];
            legacy.engine="CMX 156.0.0.1";
            string path=Path.Combine(root,"profiles",legacy.id);
            Directory.CreateDirectory(path);File.WriteAllText(Path.Combine(path,"marker"),"unchanged");
            send(new{op="upgrade",id=legacy.id,key=legacy.engine});Idle(w);
            Check(new Workspace(root).data.profiles.First().engine==Engines.FpKey&&File.Exists(Path.Combine(path,"marker"))&&
                Directory.GetFiles(Path.Combine(folder,legacy.id),"*.islet").Length==1,"simulated old binding upgraded after snapshot");
            Reject(()=>send(new{op="upgrade",id=legacy.id,key=Engines.FpKey}),"same version rejected");
            Check(send(new{op="verify"}).Contains("通过校验"),"installed Chromix verification");
        }finally{
            lock(w)foreach(var b in w.running.Values){Browser.StopFailed(b.proc);b.Dispose();}
        }
    }
    static void Main(string[] args){
        if(args.Contains("--offline-route")){
            try{OfflineRoute(Path.GetFullPath(args[0]));}catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}
            return;
        }
        if(args.Contains("--editor")){EditorTest(Path.GetFullPath(args[0]));return;}
        if(args.Length>0&&args[0]=="release"){Console.WriteLine(new JavaScriptSerializer().Serialize(Engines.CheckRelease()));return;}
        string root=Path.GetFullPath(args[0]);
        if(args.Length>1&&args[1]=="--desktop"){
            try{Desktop(root);}catch(Exception e){Console.WriteLine("FAIL "+e.GetType().Name+" "+e.Message+" "+e.StackTrace);Environment.ExitCode=1;}
            return;
        }
        if(args.Length>1&&args[1]=="--draft"){
            try{DraftTest(root);}catch(Exception e){Console.WriteLine(e.Message+" "+e.StackTrace);Environment.ExitCode=1;}
            return;
        }
        var w=new Workspace(root);
        var json=new JavaScriptSerializer();
        Func<object,string> send=q=>w.Dispatch(json.Serialize(q));
        Check(send(new{op="state"}).Contains("\"setupNeeded\":true"),"new workspace needs setup");
        send(new{op="finishSetup"});
        w=new Workspace(root);
        Check(send(new{op="state"}).Contains("\"setupNeeded\":false"),"setup persists across restarts");
        send(new{op="finishSetup"});
        Check(!File.Exists(Path.Combine(root,"workspace.json.bak")),"reopened setup preserves backups");
        send(new{op="add",items=new[]{new{name="A"},new{name="B"}}});
        var id=w.data.profiles[0].id;var other=w.data.profiles[1].id;
        string config=Path.Combine(root,"workspace.json");
        File.WriteAllText(config,"{");
        var a=new Workspace(root);
        Check(a.data.profiles.Count==2&&a.recovery!=""&&Directory.GetFiles(root,"*.damaged-*").Length==1,"corrupt config quarantined, latest restored");
        send(new{op="group",name="later"});
        File.WriteAllText(config,"{}");File.WriteAllText(config+".good","null");
        a=new Workspace(root);
        Check(a.data.profiles.Count==2&&a.recovery.Contains(".bak"),"fallback to previous config");
        send(new{op="autoBackup",enabled=false});
        Check(!new Workspace(root).data.autoBackup,"backup preference");
        File.Delete(config);
        Check(!new Workspace(root).data.autoBackup,"missing primary");
        string dir=Path.Combine(root,"profiles",id),folder=Path.Combine(root,"snapshots",id);
        Directory.CreateDirectory(Path.Combine(dir,"Default","Cache"));
        File.WriteAllText(Path.Combine(dir,"Default","Cache","dummy"),"ignored");
        string file=Path.Combine(dir,"Default","测试.sqlite");
        var bytes=new byte[2400000];new Random(7).NextBytes(bytes);
        File.WriteAllBytes(file,bytes);
        send(new{op="backup",id});Idle(w);
        var snapshot=Directory.GetFiles(folder,"*.islet").Single();string key=Path.GetFileNameWithoutExtension(snapshot);
        Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(snapshot)).Contains("测试.sqlite"),"encrypted filenames");
        File.WriteAllText(file,"before");
        send(new{op="recover",id,key});Idle(w);
        Check(File.ReadAllBytes(file).SequenceEqual(bytes)&&!File.Exists(Path.Combine(dir,"Default","Cache","dummy")),"multi-block snapshot roundtrip");
        Check(Directory.GetFiles(folder,"*.islet").Length==2,"restore point before replace");
        var foreign=Path.Combine(root,"snapshots",other);Directory.CreateDirectory(foreign);
        File.Copy(snapshot,Path.Combine(foreign,Path.GetFileName(snapshot)));
        Reject(()=>Snapshots.Restore(root,other,key),"foreign profile denied");
        Reject(()=>Snapshots.Restore(root,id,"../"+key),"invalid restore key denied");
        File.WriteAllText(file,"keep");
        using(var fs=File.OpenWrite(snapshot)){fs.SetLength(fs.Length-10);}
        send(new{op="recover",id,key});Idle(w);
        Check(File.ReadAllText(file)=="keep"&&send(new{op="live"}).Contains("恢复失败"),"truncated snapshot rejected without touching profile");
        for(int i=0;i<4;i++)Snapshots.Backup(root,id);
        Check(Directory.GetFiles(folder,"*.islet").Length==3,"three snapshots retained");
        Directory.Move(dir,dir+".previous");Snapshots.RecoverSwap(root,id);
        Check(File.ReadAllText(file)=="keep","interrupted directory swap");
        var proc=Process.GetCurrentProcess();
        string lease=Path.Combine(root,id+".pid");
        File.WriteAllText(lease,proc.Id+"\n"+proc.StartTime.ToUniversalTime().Ticks);
        send(new{op="open",id});Idle(w);
        Check(send(new{op="live"}).Contains("仍在运行"),"live lease blocks duplicate start");
        File.Delete(lease);
        w.data.profiles[0].engine="missing";w.data.profiles[1].engine="missing";
        send(new{op="open",ids=new[]{id,other}});Idle(w);
        Check(send(new{op="live"}).Contains("启动失败"),"failed launches release reservations");
        Check(Engines.ParseRelease("{\"tag_name\":\"v157.0.8103.78\"}")=="157.0.8103.78","valid release");
        Reject(()=>Engines.ParseRelease("{\"tag_name\":\"v157.0.8103.78/other\"}"),"malformed release");
        string old=Path.Combine(root,"current"),next=Path.Combine(root,"incoming");
        Directory.CreateDirectory(old);Directory.CreateDirectory(next);File.WriteAllText(Path.Combine(old,"ok"),"ok");
        Reject(()=>Engines.SwapVerified(next,old,()=>{throw new Exception();}),"failed final verification");
        Check(File.Exists(Path.Combine(old,"ok"))&&Directory.Exists(next),"kernel rollback");
        Engines.SwapVerified(next,old,()=>{});
        Check(Directory.Exists(old)&&!Directory.Exists(next)&&Directory.GetDirectories(root,"current.previous-*").Length==1,"kernel retained after update");
        File.WriteAllText(config,"{}");File.WriteAllText(config+".good","{}");File.WriteAllText(config+".bak","{}");
        Reject(()=>new Workspace(root),"fail closed when all config copies invalid");
        Check(File.ReadAllText(config)=="{}","invalid original retained");
    }
}
