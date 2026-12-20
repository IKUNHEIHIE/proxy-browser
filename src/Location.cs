using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

static class LocationPolicy {
    public static bool Number(string value,double low,double high,out double n){
        n=0;
        return value!=null&&value.Length<=32&&Regex.IsMatch(value,@"\A[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)\z")&&
            Double.TryParse(value,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out n)&&n>=low&&n<=high;
    }
    public static void Check(Profile p){
        if(!new[]{"","ip","custom","block"}.Contains(p.geo))throw new Exception("请选择有效的位置模式。");
        if(p.geo!="custom"&&(p.latitude!=""||p.longitude!=""||p.accuracy!=""))throw new Exception("只有自定义位置可以保存坐标和精度。");
        if(p.geoAllow&&p.geo!="ip"&&p.geo!="custom")throw new Exception("当前模式不能自动允许位置请求。");
        if(p.geo=="custom")Coordinates(p);
    }
    public static object Coordinates(Profile p){
        double lat,lon,accuracy;
        if(!Number(p.latitude,-90,90,out lat)||!Number(p.longitude,-180,180,out lon))
            throw new Exception("纬度应在 -90 至 90 之间，经度应在 -180 至 180 之间。");
        if(!Number(p.accuracy,0.01,10000000,out accuracy))throw new Exception("位置精度应为 0.01 至 10000000 米。");
        return new{latitude=lat,longitude=lon,accuracy};
    }
    static string Coordinate(Map data,string key,double limit){
        object value;
        if(!data.TryGetValue(key,out value)||!(value is decimal||value is int||value is long||value is double))return "";
        double number=Convert.ToDouble(value,CultureInfo.InvariantCulture);
        if(!(number>=-limit&&number<=limit))return "";
        return number.ToString("0.###############",CultureInfo.InvariantCulture);
    }
    public static void FromIP(Profile launch,Map data){
        string lat=Coordinate(data,"latitude",90),lon=Coordinate(data,"longitude",180);
        if(lat==""||lon=="")return;
        launch.geo="custom";launch.latitude=lat;launch.longitude=lon;
        // The provider supplies an area estimate, not a GPS accuracy measurement.
        launch.accuracy="25000";
    }
}

// Only for a browser launched by Islet. No TCP listener, external endpoint or arbitrary command API.
sealed partial class LocationSession : IDisposable {
    readonly AnonymousPipeServerStream send=new AnonymousPipeServerStream(PipeDirection.Out,HandleInheritability.Inheritable);
    readonly AnonymousPipeServerStream receive=new AnonymousPipeServerStream(PipeDirection.In,HandleInheritability.Inheritable);
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2097152};
    readonly ManualResetEventSlim ready=new ManualResetEventSlim();
    readonly Dictionary<int,Action<bool>> pending=new Dictionary<int,Action<bool>>();
    readonly HashSet<string> active=new HashSet<string>();
    readonly HashSet<string> frames=new HashSet<string>();
    string pagePolicy;
    object portRules;
    int sequence;
    volatile bool closing;
    string startupError;
    object position;
    string startupSize;
    public Process Start(ProcessStartInfo info,Profile p,string[] pages,Core core=null,int selected=0){
        LocationPolicy.Check(p);
        pagePolicy=PrivacyPolicy.Script(p);
        portRules=EnvironmentPolicy.Rules(p);
        startupSize=Browser.StartupSize(p);
        if(p.geo!=""&&p.geo!="custom"&&p.geo!="block")throw new Exception("位置参数尚未就绪。");
        position=p.geo=="custom"?LocationPolicy.Coordinates(p):p.geo=="block"?new object():null;
        info.Arguments+=" --no-startup-window --remote-debugging-pipe --remote-debugging-io-pipes="+
            send.GetClientHandleAsString()+","+receive.GetClientHandleAsString();
        var process=Process.Start(info);
        if(core!=null)core.Bind(process);
        try{
            send.DisposeLocalCopyOfClientHandle();receive.DisposeLocalCopyOfClientHandle();
            new Thread(()=>Run(p,pages,selected)){IsBackground=true}.Start();
            if(!ready.Wait(15000))throw new Exception("位置设置超时，该环境未能启动。");
            if(startupError!=null)throw new Exception(startupError);
            return process;
        }catch{
            Dispose();
            Browser.StopFailed(process);
            process.Dispose();
            throw;
        }
    }
    // The pipe reader owns permission callbacks. Serialize frames with diagnostic requests.
    void Send(string method,object parameters,string session,Action<bool> done){
        lock(writeLock){
            int id=++sequence;
            var request=new Map{{"id",id},{"method",method},{"params",parameters}};
            if(session!=null)request.Add("sessionId",session);
            if(done!=null)pending.Add(id,done);
            var bytes=Encoding.UTF8.GetBytes(json.Serialize(request)+"\0");
            send.Write(bytes,0,bytes.Length);
        }
    }
    void Open(string[] pages,int selected){
        int count=0;
        foreach(string page in pages){
            var options=new Map{{"url",page},{"background",count!=0&&count!=selected}};
            if(count++==0&&!String.IsNullOrEmpty(startupSize)){
                var size=startupSize.Split(',');
                options.Add("newWindow",true);
                options.Add("width",Int32.Parse(size[0]));
                options.Add("height",Int32.Parse(size[1]));
            }
            Send("Target.createTarget",options,null,ok=>{
                if(!ok)throw new Exception("内核无法打开指定启动页。");
            });
        }
    }
    void Attach(Map parameters){
        string session=(string)parameters["sessionId"];
        string kind=(string)((Map)parameters["targetInfo"])["type"];
        bool frame=kind!="page",worker=kind.EndsWith("worker",StringComparison.Ordinal);
        (frame?frames:active).Add(session);
        Func<bool> attached=()=>(frame?frames:active).Contains(session);
        Action<bool> resume=ok=>{
            if(!attached())return;
            if(!ok)throw new Exception("内核未接受位置设置。");
            Send("Runtime.runIfWaitingForDebugger",new object(),session,resumed=>{
                if(!frame&&attached()&&resumed)ready.Set();
            });
        };
        Action apply=()=>{
            if(position==null||frame)resume(true);
            else Send("Emulation.setGeolocationOverride",position,session,resume);
        };
        Action children=()=>{
            if(!attached())return;
            if(worker&&kind!="worker"){apply();return;}
            var filter=new List<object>();
            if(!worker)filter.Add(new{type="iframe"});
            if(portRules!=null)filter.Add(new{type="worker"});
            filter.Add(new{exclude=true});
            Send("Target.setAutoAttach",new{autoAttach=true,waitForDebuggerOnStart=true,flatten=true,
                filter},session,enabled=>{
                    if(!attached())return;
                    if(!enabled)throw new Exception("内核无法设置子页面隐私策略。");
                    apply();
                });
        };
        // Cross-process frames are separate targets. Install the same policy before resuming each.
        Action page=()=>{
            if(pagePolicy==""||worker){children();return;}
            Send("Page.enable",new{},session,pageEnabled=>{
                if(!attached())return;
                if(!pageEnabled)throw new Exception("内核无法启用网页隐私策略。");
                Send("Page.addScriptToEvaluateOnNewDocument",new{source=pagePolicy,runImmediately=true},session,ok=>{
                    if(!attached())return;
                    if(!ok)throw new Exception("内核无法加载网页隐私策略。");
                    children();
                });
            });
        };
        if(portRules==null){
            if(pagePolicy=="")apply();else page();
            return;
        }
        Send("Network.enable",new{maxTotalBufferSize=1,maxResourceBufferSize=1,maxPostDataSize=1},session,enabled=>{
            if(!attached())return;
            if(!enabled)throw new Exception("无法启用本地端口保护。");
            Send("Network.setBlockedURLs",portRules,session,ok=>{
                if(!attached())return;
                if(!ok)throw new Exception("内核无法应用本地端口规则，已取消启动。");
                page();
            });
        });
    }
    void Dispatch(Map msg){
        object key;
        if(msg.TryGetValue("id",out key)){
            Action<bool> done;
            int id=(int)key;
            if(ReceiveNetwork(id,msg))return;
            if(pending.TryGetValue(id,out done)){pending.Remove(id);done(!msg.ContainsKey("error"));}
        }else if(msg.TryGetValue("method",out key)){
            if((string)key=="Target.attachedToTarget")Attach((Map)msg["params"]);
            if((string)key=="Target.detachedFromTarget")frames.Remove((string)((Map)msg["params"])["sessionId"]);
            if((string)key=="Target.detachedFromTarget"&&active.Remove((string)((Map)msg["params"])["sessionId"])&&
                active.Count==0&&ready.IsSet){
                // --no-startup-window can keep the browser alive after its last tab is closed.
                Send("Target.getTargets",new object(),null,ok=>{
                    if(ok&&active.Count==0)Send("Browser.close",new object(),null,null);
                });
            }
        }
    }
    void Run(Profile p,string[] pages,int selected){
        try{
            Action<bool> attach=ok=>{
                if(!ok)throw new Exception("内核未接受网站位置权限设置。");
                var filter=new List<object>{new{type="page"}};
                if(portRules!=null){filter.Add(new{type="shared_worker"});filter.Add(new{type="service_worker"});}
                filter.Add(new{exclude=true});
                Send("Target.setAutoAttach",new{autoAttach=true,waitForDebuggerOnStart=true,flatten=true,
                    filter},null,enabled=>{
                        if(!enabled)throw new Exception("内核无法为新标签页设置位置。");
                        Open(pages,selected);
                    });
            };
            var permissions=new Queue<string>();
            if(p.geo=="block"||p.geoAllow)permissions.Enqueue("geolocation");
            if(p.blockCamera)permissions.Enqueue("camera");
            if(p.blockMic)permissions.Enqueue("microphone");
            if(p.blockLan){permissions.Enqueue("local-network");permissions.Enqueue("loopback-network");}
            Action next=null;
            next=()=>{
                if(permissions.Count==0){attach(true);return;}
                string name=permissions.Dequeue();
                string setting=name=="geolocation"&&p.geoAllow?"granted":"denied";
                Send("Browser.setPermission",new{permission=new{name},setting},null,ok=>{
                    if(!ok)throw new Exception("当前内核不支持所选权限限制 "+name+"，已取消启动。");
                    next();
                });
            };
            next();
            var buffer=new byte[16384];
            bool ignore=false;
            using(var frame=new MemoryStream()){
                while(!closing){
                    int n=receive.Read(buffer,0,buffer.Length);
                    if(n==0)break;
                    int start=0;
                    for(int i=0;i<n;i++){
                        if(buffer[i]!=0)continue;
                        if(!ignore){
                            frame.Write(buffer,start,i-start);
                            if(!NetworkEvent(frame))Dispatch(json.Deserialize<Map>(Encoding.UTF8.GetString(frame.GetBuffer(),0,(int)frame.Length)));
                        }
                        ignore=false;frame.SetLength(0);start=i+1;
                    }
                    if(!ignore)frame.Write(buffer,start,n-start);
                    if(NetworkEvent(frame)){ignore=true;frame.SetLength(0);}
                    if(frame.Length>2097152)throw new IOException();
                }
            }
        }catch(Exception ex){
            if(!closing){
                startupError=ex.GetType()==typeof(Exception)?ex.Message:"无法连接内核的配置管道。";
                if((pagePolicy!=""||portRules!=null)&&ready.IsSet)try{Send("Browser.close",new object(),null,null);}catch{}
            }
        }finally{
            if(!ready.IsSet){
                if(startupError==null)startupError="位置设置未完成，请检查该内核是否支持本地管道。";
                ready.Set();
            }
            Dispose();
        }
    }
    // Request bodies, cookies and WebSocket events are unnecessary for URL blocking.
    // Drop notifications without deserializing their payloads, including multi-frame data.
    static readonly byte[] NetworkPrefix=Encoding.ASCII.GetBytes("{\"method\":\"Network.");
    static bool NetworkEvent(MemoryStream frame){
        if(frame.Length<NetworkPrefix.Length)return false;
        var bytes=frame.GetBuffer();
        for(int i=0;i<NetworkPrefix.Length;i++)if(bytes[i]!=NetworkPrefix[i])return false;
        return true;
    }
    public void Dispose(){
        if(closing)return;
        closing=true;
        EndNetwork();
        send.Dispose();receive.Dispose();
    }
}
