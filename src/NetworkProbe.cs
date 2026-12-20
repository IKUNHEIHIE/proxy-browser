using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed partial class LocationSession {
    internal volatile string gpuState="等待内核报告";
    internal void InspectGraphics(){
        try{
            var gpu=(Map)Ask("SystemInfo.getInfo",new{},null,5000)["gpu"];
            var features=(Map)gpu["featureStatus"];
            Func<string,string> read=key=>{
                object value;
                if(!features.TryGetValue(key,out value)||!(value is string))return "未报告";
                string status=(string)value;
                if(status.Contains("software"))return "软件渲染";
                if(status.StartsWith("enabled"))return "已启用";
                if(status.StartsWith("disabled"))return "已禁用";
                if(status.StartsWith("unavailable"))return "不可用";
                return "未确认";
            };
            gpuState="GPU 光栅化"+read("rasterization")+" · WebGL "+read("webgl")+" · WebGPU "+read("webgpu");
        }catch{gpuState="内核未返回图形状态";}
    }
    readonly object writeLock=new object();
    readonly Dictionary<int,TaskCompletionSource<Map>> replies=new Dictionary<int,TaskCompletionSource<Map>>();
    bool ReceiveNetwork(int id,Map msg){
        TaskCompletionSource<Map> reply;
        lock(replies){
            if(!replies.TryGetValue(id,out reply))return false;
            replies.Remove(id);
        }
        reply.TrySetResult(msg.ContainsKey("result")?msg["result"] as Map:null);
        return true;
    }
    void EndNetwork(){
        lock(replies){
            foreach(var x in replies.Values)x.TrySetResult(null);
            replies.Clear();
        }
    }
    // Only called on diagnostic workers, never from the CDP reader thread.
    Map Ask(string method,object options,string session=null,int timeout=3500){
        var reply=new TaskCompletionSource<Map>();
        int id;
        lock(writeLock){
            if(closing)throw new IOException();
            id=++sequence;
            var msg=new Map{{"id",id},{"method",method},{"params",options}};
            if(session!=null)msg.Add("sessionId",session);
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(msg)+"\0");
            lock(replies)replies.Add(id,reply);
            try{send.Write(bytes,0,bytes.Length);}
            catch{lock(replies)replies.Remove(id);throw;}
        }
        if(!reply.Task.Wait(timeout)){lock(replies)replies.Remove(id);throw new TimeoutException(method);}
        if(reply.Task.Result==null)throw new IOException(method);
        return reply.Task.Result;
    }
    Map Evaluate(string session,string expression,int timeout){
        var response=Ask("Runtime.evaluate",new{expression,returnByValue=true,awaitPromise=true},session,timeout);
        return (Map)((Map)response["result"])["value"];
    }
    const string Script=@"(async (rtc)=>{
      if(location.href!=='about:blank')return {};
      const ip=async host=>{
        try{
          const r=await fetch('https://'+host+'.ipify.org/',{credentials:'omit',cache:'no-store',
            redirect:'error',referrerPolicy:'no-referrer',signal:AbortSignal.timeout(6500)});
          if(r.ok)return (await r.text()).trim().slice(0,64)
        }catch{}
        return ''
      };
      const ice=()=>new Promise(resolve=>{
        let pc,timer;const items=[];
        const done=state=>{clearTimeout(timer);resolve({state,items});pc?.close()};
        try{
          pc=new RTCPeerConnection({iceServers:[{urls:'stun:stun.l.google.com:19302'}]});
          timer=setTimeout(()=>done('timeout'),5200);
          pc.onicecandidate=({candidate:c})=>{
            if(!c)return done('complete');
            if(items.length<32&&c.type!=='relay')items.push(c.address||c.candidate.split(' ')[4]);
          };
          pc.createDataChannel('test');
          pc.createOffer().then(o=>pc.setLocalDescription(o)).catch(()=>done('error'));
        }catch{done('error')}
      });
      const [v4,v6,candidates]=await Promise.all([ip('api'),ip('api6'),rtc?ice():null]);
      return {v4,v6,candidates}
    })";
    // Use the browser's own network service for the two cross-origin API responses.
    // Only fixed HTTPS origins and names derived from a validated test ID are accepted.
    Map DnsApi(string session,string frame,string path){
        var response=Ask("Network.loadNetworkResource",new{frameId=frame,url="https://dnsleak.dev/api/"+path,
            options=new{disableCache=true,includeCredentials=false}},session,7500);
        var r=(Map)response["resource"];
        if(!true.Equals(r["success"])||Convert.ToInt32(r["httpStatusCode"])!=200)throw new IOException();
        var handle=(string)r["stream"];
        try{
            using(var body=new MemoryStream()){
                while(body.Length<262144){
                    var part=Ask("IO.read",new{handle,size=65536},session);
                    string text=(string)part["data"];
                    byte[] raw=part.ContainsKey("base64Encoded")&&true.Equals(part["base64Encoded"])?
                        Convert.FromBase64String(text):Encoding.UTF8.GetBytes(text);
                    body.Write(raw,0,raw.Length);
                    if(true.Equals(part["eof"]))return new JavaScriptSerializer().Deserialize<Map>(Encoding.UTF8.GetString(body.ToArray()));
                    if(raw.Length==0)throw new IOException();
                }
                throw new IOException();
            }
        }finally{Ask("IO.close",new{handle},session);}
    }
    void DnsCheck(string session,NetworkReading result){
        var frame=(Map)((Map)Ask("Page.getFrameTree",new{},session)["frameTree"])["frame"];
        string fid=(string)frame["id"];
        var start=DnsApi(session,fid,"new");
        string test=(string)start["testId"];
        if(!Regex.IsMatch(test,@"\A[a-z0-9]{6,32}\z"))throw new InvalidDataException();
        var names=NetworkReading.List(start["hostnames"]).Cast<string>().Distinct().ToArray();
        if(names.Length<2||names.Length>32||!names.Any(n=>n.Contains("-q"))||!names.Any(n=>n.Contains("-a"))||
            names.Any(n=>!Regex.IsMatch(n,@"\A"+test+@"-[aq]\d{2}\.t\.dnsleak\.dev\z")))throw new InvalidDataException();
        // The authoritative DNS lookup is the observation. The HTTPS requests can
        // fail TLS or CORS after resolving, and their response bodies are never read.
        var expression=@"(async names=>{
          if(location.href!=='about:blank')return {};
          await Promise.allSettled(names.map(n=>fetch('https://'+n+'/',{mode:'cors',credentials:'omit',
            cache:'no-store',redirect:'error',referrerPolicy:'no-referrer',signal:AbortSignal.timeout(3600)})));
          await new Promise(resolve=>setTimeout(resolve,1100));return {done:true}
        })("+new JavaScriptSerializer().Serialize(names)+")";
        if(!true.Equals(Evaluate(session,expression,8500)["done"]))return;
        var report=DnsApi(session,fid,"result/"+test);
        if(!test.Equals(report["testId"]))throw new InvalidDataException();
        result.Dns(report,names.Length);
        if(result.lookups<names.Length){
            System.Threading.Thread.Sleep(2100);
            var retry=DnsApi(session,fid,"result/"+test);
            if(test.Equals(retry["testId"]))result.Dns(retry,names.Length);
        }
    }
    internal NetworkReading Measure(bool dns,bool rtc,Action<NetworkReading> initial=null){
        var result=new NetworkReading();
        string target=null;
        try{
            target=(string)Ask("Target.createTarget",new{url="about:blank",hidden=true,background=true})["targetId"];
            var session=(string)Ask("Target.attachToTarget",new{targetId=target,flatten=true})["sessionId"];
            Ask("Runtime.runIfWaitingForDebugger",new{},session);
            try{result.Read(Evaluate(session,Script+(rtc?"(true)":"(false)"),11000));}catch{result.error="浏览器出口请求未完成";}
            if(dns){
                result.dns="pending";
                if(initial!=null)initial(result);
                result.dns="unknown";
                try{DnsCheck(session,result);}catch{result.dns="unknown";}
            }
        }catch{result.error="内核诊断通道不可用";}
        finally{if(target!=null&&!closing)try{Ask("Target.closeTarget",new{targetId=target});}catch{}}
        return result;
    }
}
