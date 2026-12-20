using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

class Profile {
    public string id="",name="",group="",tags="",note="",engine="Chrome",lang="",size="",zoom="",proxy="",urls="",last="",created="";
    // Profiles saved before 0.4 explicitly bypassed the system proxy.
    public string platform="",alias="",start="default",network="direct";
    public bool noGL,restrictRtc=true,trash,mute,noGPU,maximize;
    // Empty rtcPolicy keeps the original restrictRtc setting for existing workspaces.
    public string rtcPolicy="",turnIp="",canvasAllow="";
    public bool canvasFrames,probeUdp;
    public bool portGuard,noWebGPU,preferGPU;
    public string portAllow="",launchOptions="",dnt="",localName="",localMac="";
    public bool restoreTabs=true,skipNetwork;
    public bool blockCanvas,blockDevices,blockXR,reduceMotion,strictGL;
    // Old profiles intentionally retain the original hardware and display path.
    public bool warp;
    public string colorProfile="",gpuModel="";
    public int seed;
    public string deviceName="",mac="";
    public List<Revision> history=new List<Revision>();
    public bool blockCamera,blockMic,blockLan;
    public string cpu="",timezone="",screen="",ram="";
    // Missing fields in older workspaces are deliberately false.
    public bool ipLang,ipZone;
    public bool requireProxy,verifyRoute;
    public void CheckRoute(){
        EnvironmentPolicy.Check(this);
        PrivacyPolicy.Check(this);
        if(verifyRoute&&String.IsNullOrEmpty(proxy))throw new Exception("节点预检需要绑定代理。");
        if(requireProxy && (String.IsNullOrWhiteSpace(proxy)||!restrictRtc))
            throw new Exception("仅限绑定代理的环境必须选择节点并限制非代理 UDP。");
    }
    public string geo="",latitude="",longitude="",accuracy="";
    public bool geoAllow;
    public Profile LaunchCopy(){return (Profile)MemberwiseClone();}
    public bool varyCanvas,nativeAudio,nativeGpu,varyFonts,nativeRects;
    public int number;
    public void Check(Data d){
        name=(name??"").Trim();
        if(name.Length==0||name.Length>100||name.Any(Char.IsControl))throw new Exception("环境名称需要 1 至 100 个字符。");
        if((group??"").Length>32 || (tags??"").Length>128 || (note??"").Length>2000)throw new Exception("分组、标签或备注太长。");
        platform=(platform??"").Trim();alias=(alias??"").Trim();
        if(platform.Length>100||alias.Length>100||platform.Any(Char.IsControl)||alias.Any(Char.IsControl))throw new Exception("平台和账号别名均不能超过 100 字。");
        if(!new[]{"default","blank","inspect"}.Contains(start))throw new Exception("请重新选择启动方式。");
        Engines.PathFor(engine);
        GraphicsPolicy.Check(this);
        LocationPolicy.Check(this);
        CheckRoute();
        Fingerprint.Check(this);
        if(network!="system"&&network!="direct")throw new Exception("请重新选择连接方式。");
        if(!String.IsNullOrEmpty(proxy))network="direct";
        if(!String.IsNullOrEmpty(proxy)&&!d.nodes.Any(n=>n.id==proxy))throw new Exception("绑定的代理不存在。");
        if(rtcPolicy=="udp"&&d.nodes.Any(n=>n.id==proxy&&n.kind=="HTTP"))
            throw new Exception("HTTP 节点不支持 TURN / UDP，请更换节点。");
        if(ipZone&&!Engines.IsFingerprint(engine))throw new Exception("当前内核仅支持系统时区。");
        if((lang!=""&&!LocalePolicy.Languages.Contains(lang))
            ||!new[]{"","1024,768","1280,720","1366,768","1440,900","1600,900","1920,1080"}.Contains(size)
            ||!new[]{"","1","1.25","1.5","2"}.Contains(zoom))throw new Exception("窗口或语言参数无效。");
        var pages=(urls??"").Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries).Select(v=>v.Trim()).Where(v=>v!="").ToArray();
        if(pages.Length>12 || pages.Sum(v=>v.Length)>8192)throw new Exception("最多 12 个启动页面，总长度不超过 8192。");
        foreach(var v in pages){
            Uri u;
            if(v.Any(Char.IsControl)||v.Contains("\"")||v.Contains("\\")||!Uri.TryCreate(v,UriKind.Absolute,out u)
                || (u.Scheme!="http"&&u.Scheme!="https") || u.UserInfo!="")throw new Exception("启动页需为不含账号密码的 HTTP 或 HTTPS 网址，每行一个。");
        }
        urls=String.Join("\n",pages.Distinct(StringComparer.Ordinal));
        group=(group??"").Trim(); tags=(tags??"").Trim();
        if(group!=""&&!d.groups.Contains(group))d.groups.Add(group);
    }
}
class Data {
    public List<PreferenceTemplate> templates=new List<PreferenceTemplate>();
    public NetworkOptions networkOptions=new NetworkOptions();
    public Dictionary<string,string> exits=new Dictionary<string,string>();
    public List<Subscription> subscriptions=new List<Subscription>();
    public List<Node> nodes=new List<Node>();
    public List<Profile> profiles=new List<Profile>();
    public List<string> groups=new List<string>();
    public int seq;
    public bool autoBackup=true;
}
class Request {
    public NetworkOptions settings;
    public bool rotate,enabled;
    public string key;
    public string op,id,name,link,group,nodeName;
    public string[] ids,tickets;
    public int count;
    public Profile profile;
    public Profile[] items;
}

class Browser : IDisposable {
    public static Dictionary<string,string> Paths=Find();
    static Dictionary<string,string> Find(){
        var result=new Dictionary<string,string>();
        foreach(string dir in new[]{"ProgramW6432","ProgramFiles","ProgramFiles(x86)","LOCALAPPDATA"}){
            var root=Environment.GetEnvironmentVariable(dir);
            if(root==null)continue;
            foreach(var pair in new[]{new[]{"Chrome",@"Google\Chrome\Application\chrome.exe"},new[]{"Edge",@"Microsoft\Edge\Application\msedge.exe"}}){
                string path=Path.Combine(root,pair[1]);
                if(File.Exists(path)&&!result.ContainsKey(pair[0]))result.Add(pair[0],path);
            }
        }
        return result;
    }
    public Process proc;
    public bool forced;
    public Core core;
    public SessionLocale locale;
    internal string rtcMode;
    internal bool probeUdp;
    internal LocationSession location;
    public bool Alive{get{return proc!=null&&!proc.HasExited;}}
    public bool Broken{get{return core!=null&&!core.Alive;}}
    public static string Common(string dir,bool noWebGPU=false){
        return "--user-data-dir=\""+dir+"\" --no-first-run --no-default-browser-check --disable-background-mode --disable-sync --disable-background-networking --disable-features=msEdgeFirstRunExperience"+(noWebGPU?",WebGPUService":"");
    }
    // Only size the startup window. The user remains free to move or resize it.
    public static string StartupSize(Profile f){
        if(f.maximize)return "";
        if(f.engine!=Engines.FpKey)return f.size;
        var screen=Fingerprint.Screen(f).Split('x');
        int width=Int32.Parse(screen[0]),height=Int32.Parse(screen[1])-Fingerprint.TaskbarHeight;
        var requested=(f.size==""?"1280,900":f.size).Split(',');
        // Windows can round each edge outwards when translating DIP at fractional scaling.
        return Math.Min(width-4,Int32.Parse(requested[0]))+","+Math.Min(height-4,Int32.Parse(requested[1]));
    }
    public static string Arguments(Profile f,string dir,Core core){
        f.CheckRoute();
        var a=Common(dir,f.noWebGPU)+" --new-window"+Fingerprint.Arguments(f)+GraphicsPolicy.Arguments(f);
        a+=EnvironmentPolicy.Arguments(f);
        if(f.lang!="")a+=" --lang="+f.lang+" --accept-lang="+f.lang;
        string startup=StartupSize(f);
        if(f.maximize)a+=" --start-maximized";
        else if(startup!="")a+=" --window-size="+startup;
        if(f.mute)a+=" --mute-audio";
        if(f.noGPU||f.strictGL)a+=" --disable-gpu";
        if(f.strictGL)a+=" --disable-software-rasterizer";
        if(f.zoom!="")a+=" --force-device-scale-factor="+f.zoom;
        if(f.noGL||f.strictGL)a+=" --disable-webgl";
        if(f.blockCanvas)a+=" --disable-reading-from-canvas";
        if(f.reduceMotion)a+=" --force-prefers-reduced-motion";
        var disabled=new List<string>();
        if(f.blockDevices)disabled.AddRange(new[]{"WebUSB","WebBluetooth","WebHID","Serial"});
        if(f.blockXR)disabled.AddRange(new[]{"WebXR","Presentation"});
        if(disabled.Count!=0)a+=" --disable-blink-features="+String.Join(",",disabled);
        if(f.restrictRtc||core!=null)a+=" --force-webrtc-ip-handling-policy=disable_non_proxied_udp";
        if(core!=null)a+=" --disable-quic --proxy-server=socks5://127.0.0.1:"+core.port;
        else if(!String.IsNullOrEmpty(f.proxy))throw new Exception("已绑定的代理未就绪，已取消启动。");
        else if(f.network=="direct")a+=" --no-proxy-server";
        else if(f.network!="system")throw new Exception("连接方式无效，已取消启动。");
        return a;
    }
    public static string InspectionUrl(string root,Profile f){
        // The local page gets only the expected settings, never the node or profile identity.
        string[] expected={f.blockCanvas?"canvas":null,f.blockDevices?"devices":null,f.blockXR?"xr":null,
            f.strictGL?"gl":f.noGL?"pageGL":null,f.reduceMotion?"motion":null};
        return new Uri(Path.Combine(root,"inspect.html")).AbsoluteUri+"#expect="+
            String.Join(",",expected.Where(x=>x!=null))+"&lang="+Uri.EscapeDataString(f.lang??"")+"&zoom="+Uri.EscapeDataString(f.zoom??"")+
              Fingerprint.Inspection(f)+GraphicsPolicy.Inspection(f)+
              "&rtc="+PrivacyPolicy.Rtc(f)+"&canvasMode="+PrivacyPolicy.Canvas(f)+
              (f.noWebGPU?"&webgpu=off":"")+(f.preferGPU?"&preferGPU=1":"")+
              (f.dnt==""?"":"&dnt="+f.dnt)+(f.portGuard?"&guard=1":"")+
              (f.blockCamera?"&camera=deny":"")+(f.blockMic?"&microphone=deny":"")+
              (f.blockLan?"&local-network=deny&loopback-network=deny":"");
    }
    public Browser(Profile f,Node n,string root,string special,bool inspectOnly=false,bool monitor=false){
        f.CheckRoute();
        if(f.requireProxy && (n==null||n.id!=f.proxy))throw new Exception("绑定节点不可用，已取消启动。");
        if(Engines.IsFingerprint(f.engine))Engines.VerifyFingerprintEngine(f.engine);
        if(!String.IsNullOrEmpty(f.proxy)&&n==null)throw new Exception("代理不存在，已取消启动。");
        var dir=Path.Combine(root,"profiles",f.id);
        Directory.CreateDirectory(dir);
        try{
            rtcMode=PrivacyPolicy.Rtc(f);
            if(n!=null){
                var route=new Route(n.Link());
                core=new Core(route,f.probeUdp,f.turnIp);
                probeUdp=f.probeUdp;
                if(f.verifyRoute&&monitor&&!f.skipNetwork&&!Connectivity.CheckRoute(core).ok)
                    throw new Exception("未能通过节点访问检测服务，已取消启动。请检查节点或调整启动预检。");
            }
            var saved=f;
            f=LocalePolicy.Resolve(saved,()=>LocalePolicy.Request(saved,core),out locale);
            if(core!=null&&!core.Alive)throw new Exception("代理已退出，已取消启动。");
            if(inspectOnly)special=InspectionUrl(root,f);
            var pages=special==null?f.urls.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Select(v=>new Uri(v).AbsoluteUri).ToList():new List<string>{special};
            var inspect=InspectionUrl(root,f);
            if(special==null && f.start=="inspect")pages.Insert(0,inspect);
            if(pages.Count==0)pages.Add(f.start=="blank"?"about:blank":inspect);
            var previous=f.restoreTabs&&special==null?SessionTabs.Load(dir):null;
            if(previous!=null)pages=previous.urls;
            var info=new ProcessStartInfo(Engines.PathFor(f.engine),Arguments(f,dir,core)){UseShellExecute=false};
            EnvironmentPolicy.Tracking(dir,f.dnt);
            // Restored URLs stay off the command line. Permissions are set before navigation.
            if(previous==null&&!monitor&&f.geo==""&&!f.blockCamera&&!f.blockMic&&!f.blockLan&&!PrivacyPolicy.NeedsPage(f)){
                info.Arguments+=" "+String.Join(" ",pages.Select(v=>"\""+v+"\""));
                proc=Process.Start(info);
                if(core!=null)core.Bind(proc);
            }else{
                location=new LocationSession();
                proc=location.Start(info,f,pages.ToArray(),core,previous==null?0:previous.selected);
                ThreadPool.QueueUserWorkItem(_=>location.InspectGraphics());
            }
            if(proc.WaitForExit(250))throw new Exception("浏览器未保持运行，请检查该环境是否已打开。");
        }catch{StopFailed(proc);Dispose();throw;}
    }
    public static void StopFailed(Process process){
        if(process==null)return;
        try{
            if(!process.HasExited&&(!process.CloseMainWindow()||!process.WaitForExit(1500))){
                if(!process.HasExited){process.Kill();process.WaitForExit(3000);}
            }
        }catch{}
    }
    public void Close(){
        if(!Alive)return;
        proc.Refresh();
        if(!proc.CloseMainWindow()&&Alive)throw new Exception("请在浏览器窗口中完成关闭。");
    }
    public void Dispose(){if(location!=null)location.Dispose();if(core!=null)core.Dispose(); if(proc!=null)proc.Dispose();}
}

partial class Workspace {
    public Data data;
    public readonly string root;
    readonly string path;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16777216};
    public Dictionary<string,Browser> running=new Dictionary<string,Browser>();
    Dictionary<string,SessionLocale> Locales(){
        return running.Where(x=>x.Value.locale!=null).ToDictionary(x=>x.Key,x=>x.Value.locale);
    }
    public Workspace(string dir){
        root=dir;Directory.CreateDirectory(root);
        path=Path.Combine(dir,"workspace.json");
        data=LoadConfig();
        LoadExits();
        nextHealth=DateTime.UtcNow.AddMinutes(data.networkOptions.interval);
    }
    static string Now(){return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");}
    static string Id(){return Guid.NewGuid().ToString("N");}
    static void ConfigureNode(Data d,Node node,string name,string link){
        node.name=(name??"").Trim();
        if(!String.IsNullOrWhiteSpace(link)){
            link=link.Trim();
            if(d.nodes.Any(n=>n.id!=node.id && n.Link().Split('#')[0]==link.Split('#')[0]))throw new Exception("该代理已存在，请从已保存代理中选择。");
            node.Set(link);
        }
        if(node.secret==null||node.name.Length==0||node.name.Length>80||node.name.Any(Char.IsControl))throw new Exception("请填写有效链接，名称不超过 80 个字符。");
    }
    string[] MaintenanceIds(){lock(this)return data.profiles.Where(f=>f.engine==Engines.FpKey).Select(f=>f.id).ToArray();}
    public string Dispatch(string body){
        // A large browser download must not block profile reaping or status queries.
        var parser=new JavaScriptSerializer{MaxJsonLength=16777216};
        var q=parser.Deserialize<Request>(body);
        if(q.op=="importNodes"||q.op=="subscribe"||q.op=="syncSubscription"){
            XrayManager.Verified();
            return ImportNodes(q,parser);
        }
        if(q.op=="xrayLatest")return parser.Serialize(XrayManager.Latest());
        if(q.op=="xrayProgress")return parser.Serialize(new{progress=XrayManager.Progress});
        if(q.op=="xrayInstall"||q.op=="xrayRollback"){
            XrayManager.Change(q.key,q.op=="xrayRollback");
            return parser.Serialize(new{msg="已启用 "+Core.Version+"，现有会话将在重启后使用新版本。"});
        }
        if(q.op=="xrayVerify")return parser.Serialize(new{msg=XrayManager.Inspect()});
        if(q.op=="chromix")return parser.Serialize(Engines.CheckRelease());
        if(q.op=="verify"||q.op=="repair"){
            lock(this){
                if(maintaining||data.profiles.Any(f=>f.engine==Engines.FpKey&&InUse(f.id)))
                    throw new Exception("请等待所有 Chromix 环境及任务结束。");
                maintaining=true;
            }
            try{
                foreach(var id in MaintenanceIds())CheckLease(id);
                if(q.op=="repair")Engines.Install(Engines.FpKey,true);
                Engines.PathFor(Engines.FpKey);
                Engines.VerifyFingerprintEngine(Engines.FpKey);
                return parser.Serialize(new{msg=q.op=="repair"?"已安装并校验受信任的 Chromix 版本":"Chromix 版本与两个核心文件的哈希均通过校验。"});
            }finally{lock(this)maintaining=false;}
        }
        if(q.op=="catalog")return parser.Serialize(new{version=Engines.Stable()});
        if(q.op=="install"){Engines.Install(q.id);return parser.Serialize(new{choices=Engines.List()});}
        if(q.op=="progress")return parser.Serialize(new{progress=Engines.Progress});
        if(q.op=="routePreview"){
            string link=null;
            if(q.id=="inline"){
                if(String.IsNullOrWhiteSpace(q.link))throw new Exception("请填写代理链接。");
                link=q.link.Trim();
            }else if(q.id!="system"&&q.id!="direct"){
                Node selected;
                lock(this)selected=data.nodes.Find(n=>n.id==q.id);
                if(selected==null)throw new Exception("请选择有效节点。");
                link=selected.Link();
                if(String.IsNullOrWhiteSpace(link))throw new Exception("无法读取该节点。");
            }
            return parser.Serialize(RoutePreview.Measure(link,q.id=="system"));
        }
        if(q.op=="connect"){
            Node selected;
            lock(this)selected=data.nodes.Find(n=>n.id==q.id);
            if(selected==null)throw new Exception("代理不存在，请刷新列表。");
            var result=Connectivity.Check(selected);
            lock(this)SaveCheck(selected,result);
            return parser.Serialize(result);
        }
        lock(this){
            Reap();
            if(q.op=="finishSetup"){
                // First use creates the normal workspace. Never rewrite an existing
                // workspace or rotate its backups just for reopening the wizard.
                if(!File.Exists(path))Save(data);
                return "{}";
            }
            if(q.op=="checkNetwork")return CheckNetwork(q);
            if(q.op=="configureNetwork")return ConfigureNetwork(q.settings);
            if(q.op=="clearNetwork")return ClearNetwork();
            if(q.op=="preview")return Preview(q.count);
            if(q.op=="upgrade")return Upgrade(q.id,q.key);
            if(q.op=="open"||q.op=="inspect"||q.op=="extensions")return QueueLaunch(q);
            if(q.op=="live"||q.op=="state")UpdateTurnCounters();
            if(q.op=="backup"||q.op=="recover"||q.op=="snapshots"||q.op=="terminate"){
                var selected=data.profiles.Find(f=>f.id==q.id&&!f.trash);
                if(selected==null)throw new Exception("环境不存在。");
                if(q.op=="snapshots")return json.Serialize(new{items=Snapshots.List(root,q.id)});
                if(q.op=="terminate"){
                    Browser b;
                    if(!running.TryGetValue(q.id,out b)||!b.Alive||q.key!=b.proc.Id.ToString())throw new Exception("进程已改变，请刷新后重试。");
                    b.proc.Kill();b.forced=true;
                    return json.Serialize(new{msg="已请求结束该环境的主进程"});
                }
                if(q.op=="recover"&&String.IsNullOrEmpty(q.key))throw new Exception("请选择快照。");
                ScheduleCopy(q.id,q.op=="recover"?q.key:null,false);
                return json.Serialize(new{msg="已加入本机任务队列"});
            }
            if(q.op=="live")return json.Serialize(new{networkNames=data.profiles.Where(f=>reports.ContainsKey(f.id)).ToDictionary(f=>f.id,f=>f.name),reports,exits,health=HealthState(),data.networkOptions,jobs,notices,recovery,upgrades=data.profiles.Where(CanUpgrade).Select(p=>p.id).ToArray(),gpuStates=running.Where(x=>x.Value.location!=null).ToDictionary(x=>x.Key,x=>x.Value.location.gpuState),pids=running.ToDictionary(x=>x.Key,x=>x.Value.proc.Id),last=data.profiles.Where(f=>f.last!="").ToDictionary(f=>f.id,f=>f.last),live=running.Keys.ToArray(),locales=Locales(),broken=running.Where(k=>k.Value.Broken).Select(k=>k.Key).ToArray()});
            if(q.op=="state")return json.Serialize(new{
                setupNeeded=!File.Exists(path),data.templates,
                reports,exits,health=HealthState(),data.networkOptions,jobs,notices,recovery,upgrades=data.profiles.Where(CanUpgrade).Select(p=>p.id).ToArray(),data.autoBackup,gpuStates=running.Where(x=>x.Value.location!=null).ToDictionary(x=>x.Key,x=>x.Value.location.gpuState),pids=running.ToDictionary(x=>x.Key,x=>x.Value.proc.Id),data.profiles,data.groups,nodes=data.nodes.Select(n=>n.Public()).ToArray(),live=running.Keys.ToArray(),
                broken=running.Where(k=>k.Value.Broken).Select(k=>k.Key).ToArray(),choices=Engines.List(),
                fpKey=Engines.FpKey,legacyKey=Engines.LegacyKey,zones=Fingerprint.Zones,threads=Fingerprint.Threads,
                languages=LocalePolicy.Languages,locales=Locales(),
                screens=Fingerprint.Screens,memorySizes=Fingerprint.MemorySizes,gpuModels=GraphicsPolicy.Models(),
                launchSwitches=EnvironmentPolicy.Switches,localThreads=Environment.ProcessorCount,
                subscriptions=data.subscriptions.Select(x=>x.Public()).ToArray(),core=Core.Version,corePath=Core.Exe,previousCore=XrayManager.Previous,root
            });
            var d=json.Deserialize<Data>(json.Serialize(data));
            var ids=(q.ids??new[]{q.id}).Distinct().ToArray();
            var rows=d.profiles.Where(f=>ids.Contains(f.id)).ToList();
            var node=d.nodes.Find(n=>n.id==q.id);
            string msg="已保存";
            var warnings=new List<string>();
            switch(q.op){
                case "saveTemplate":case "deleteTemplate":
                    ChangeTemplate(d,q);
                    Save(d);
                    return json.Serialize(new{d.templates});
                case "unsubscribe":
                    d.subscriptions.RemoveAll(x=>x.id==q.id);
                    msg="已移除订阅，已导入的节点和环境保持不变。";break;
                case "autoBackup":d.autoBackup=q.enabled;break;
                case "node":
                    if(node==null){
                        if(!String.IsNullOrEmpty(q.id))throw new Exception("代理不存在。");
                        node=new Node{id=Id()};d.nodes.Add(node);
                    }
                    if(d.profiles.Any(f=>f.proxy==node.id&&InUse(f.id)))throw new Exception("请先关闭正在使用该代理的环境。");
                    ConfigureNode(d,node,q.name,q.link);
                    break;
                case "check":
                    if(node==null&&String.IsNullOrWhiteSpace(q.link))throw new Exception("请选择代理或填写节点链接。");
                    var route=new Route(node==null?q.link.Trim():node.Link());
                    Core.Validate(route);
                    using(var core=new Core(route))return json.Serialize(new{msg="已通过配置校验和本地 SOCKS5 握手，未测试远端。"});
                case "removeNode":
                    if(node==null)throw new Exception("代理不存在。");
                    if(d.profiles.Any(f=>f.proxy==node.id))throw new Exception("仍有环境引用此代理，请先解除绑定，含回收站内的环境。");
                    d.nodes.Remove(node);msg="已移除代理";break;
                case "group":
                    string g=(q.name??"").Trim();
                    if(g.Length==0||g.Length>32||d.groups.Contains(g))throw new Exception("分组名为空、太长或已存在。");
                    d.groups.Add(g);
                    if(!String.IsNullOrEmpty(q.group)){
                        if(!d.groups.Remove(q.group))throw new Exception("原分组不存在。");
                        foreach(var f in d.profiles.Where(f=>f.group==q.group))f.group=g;
                    }
                    break;
                case "ungroup":
                    if(!d.groups.Remove(q.group))throw new Exception("分组不存在。");
                    foreach(var f in d.profiles.Where(f=>f.group==q.group))f.group="";
                    msg="已移至未分组";break;
                case "save":
                case "add":
                    var add=q.op=="add";
                    var items=add?q.items:new[]{q.profile};
                    if(items==null||items.Length==0||items.Length>200)throw new Exception("单次可新增 1 至 200 个环境。");
                    if(q.tickets!=null&&(q.tickets.Length!=items.Length||q.tickets.Any(String.IsNullOrEmpty)||
                       q.tickets.Distinct().Count()!=items.Length))throw new Exception("请重新生成环境预览。");
                    int previewIndex=0;
                    if(q.link!=null){
                        var inline=new Node{id=Id()};
                        ConfigureNode(d,inline,q.nodeName,q.link);
                        d.nodes.Add(inline);
                        foreach(var f in items)f.proxy=inline.id;
                    }
                    foreach(var f in items){
                        if((add||String.IsNullOrEmpty(f.id))&&String.IsNullOrWhiteSpace(f.name))f.name="环境 "+(d.seq+1);
                        if(!add && !String.IsNullOrEmpty(f.id)){
                            var old=d.profiles.Find(v=>v.id==f.id&&!v.trash);
                            if(old==null||InUse(f.id))throw new Exception("请先关闭环境再编辑。");
                            if(old.engine!=f.engine)throw new Exception("请复制到新环境再更换浏览器。");
                            AssignDevice(f,old,d,q.rotate,q.tickets==null?null:q.tickets[previewIndex++]);
                            f.number=old.number;f.last=old.last;f.created=old.created;
                            d.profiles[d.profiles.IndexOf(old)]=f;
                        }else{
                            AssignDevice(f,null,d,q.rotate,q.tickets==null?null:q.tickets[previewIndex++]);
                            f.id=Id();f.number=++d.seq;f.created=Now();f.last="";
                            d.profiles.Insert(0,f);
                        }
                        f.trash=false;
                    }
                    break;
                case "close":case "move":case "trash":case "restore":
                    if(rows.Count==0||rows.Count!=ids.Length)throw new Exception("未找到选中的环境。");
                    if(q.op=="move"&&q.group!=""&&!d.groups.Contains(q.group))throw new Exception("目标分组不存在。");
                    if(q.op=="trash"&&rows.Any(f=>InUse(f.id)))throw new Exception("请先关闭环境并等待任务完成。");
                    var errors=new List<string>();int count=0;
                    foreach(var f in rows){
                        if(q.op=="move"){f.group=q.group;continue;}
                        if(q.op=="trash"||q.op=="restore"){f.trash=q.op=="trash";continue;}
                        try{
                            if(running.ContainsKey(f.id)){running[f.id].Close();count++;}
                            else if(jobs.ContainsKey(f.id))errors.Add(f.name+" · 请等待当前任务结束");
                        }catch(Exception e){errors.Add(f.name+" · "+e.Message);}
                    }
                    if(q.op=="close")return json.Serialize(new{msg=errors.Count>0?String.Join("\n",errors):"已请求关闭 "+count+" 个环境"});
                    if(q.op=="trash")msg="已移入回收站";
                    if(q.op=="restore")msg="已恢复环境";
                    if(q.op=="move")msg="已移动分组";
                    break;
                default:throw new Exception("未知操作。");
            }
            Save(d);
            if((q.op=="save"||q.op=="add")&&q.tickets!=null)foreach(var key in q.tickets)drafts.Remove(key);
            return json.Serialize(new{msg,warnings,savedId=q.op=="save"?q.profile.id:null});
        }
    }
}
