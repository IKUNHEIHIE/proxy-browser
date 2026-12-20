using System;
using System.Linq;
using System.Collections.Generic;

// Drafts are issued by the workspace. Neither imports nor the browser can choose a seed.
class DeviceDraft {
    public string key,deviceName,mac;
    public int seed;
    public DeviceDraft(){}
    public DeviceDraft(int value){
        seed=value;
        key=Guid.NewGuid().ToString("N");
        string hex=Guid.NewGuid().ToString("N").ToUpperInvariant();
        deviceName="DESKTOP-"+hex.Substring(0,7);
        mac="02-"+String.Join("-",Enumerable.Range(0,5).Select(i=>hex.Substring(8+i*2,2)));
    }
}
class Revision {
    public string time,deviceName,mac,cpu,ram,screen,graphics,color,lang,zone,location,privacy;
    public int seed;
    public static Revision Capture(Profile p,string time){
        bool modern=p.engine==Engines.FpKey;
        return new Revision{
            time=time,seed=p.seed,deviceName=p.deviceName,mac=p.mac,
            cpu=p.cpu=="native"?"本机":Engines.IsFingerprint(p.engine)?Fingerprint.Count(p).ToString():"",
            ram=p.ram=="native"?"本机":modern?Fingerprint.Memory(p):"",screen=modern?Fingerprint.Screen(p):"",
            graphics=p.warp?"WARP":p.noGL||p.strictGL?"限制 WebGL":p.gpuModel!=""?p.gpuModel:"默认",
            color=p.colorProfile,lang=p.ipLang?"IP":p.lang,zone=p.ipZone?"IP":p.timezone,location=p.geo,
            privacy=String.Join(" · ",new[]{p.blockCamera?"禁用摄像头":null,p.blockMic?"禁用麦克风":null,
                p.portGuard?"端口保护 "+p.portAllow:null,p.noWebGPU?"禁用 WebGPU":null,p.preferGPU?"优先硬件加速":null,
                p.dnt==""?null:"DNT "+p.dnt,p.launchOptions==""?null:p.launchOptions.Replace("\n"," "),
                p.blockLan?"限制本地网络":null,p.blockCanvas?"限制 Canvas":p.canvasFrames?"限制跨源 Canvas":null,
                p.rtcPolicy=="off"?"禁用网页连接":p.rtcPolicy=="udp"?"代理 UDP":p.rtcPolicy=="relay"?"仅 TURN 中继":p.restrictRtc?"限制 UDP":null,
                p.probeUdp?"节点 UDP 探测":null,
                p.varyFonts?"限制字体":null,p.varyCanvas&&!p.blockCanvas?"Canvas 扰动":null,
                p.blockDevices?"限制外设":null,p.blockXR?"限制 XR":null,p.geoAllow?"允许定位":null,
                p.noGPU?"禁用 GPU":null,p.reduceMotion?"减少动效":null,p.requireProxy?"锁定代理":null,
                Engines.IsFingerprint(p.engine)&&!p.nativeAudio?"音频隔离":null}.Where(x=>x!=null))
        };
    }
}
partial class Workspace {
    readonly Dictionary<string,DeviceDraft> drafts=new Dictionary<string,DeviceDraft>();
    readonly Queue<string> issued=new Queue<string>();
    string Preview(int count){
        if(count<1||count>200)throw new Exception("预览数量应在 1 到 200 之间。");
        var used=new HashSet<int>(data.profiles.Select(p=>p.seed).Concat(drafts.Values.Select(x=>x.seed)));
        var result=new List<DeviceDraft>();
        for(int i=0;i<count;i++){
            int seed;
            do{seed=BitConverter.ToInt32(Guid.NewGuid().ToByteArray(),0)&Int32.MaxValue;}while(seed==0||!used.Add(seed));
            var draft=new DeviceDraft(seed);
            result.Add(draft);
            drafts.Add(draft.key,draft);
            issued.Enqueue(draft.key);
            while(issued.Count>2048)drafts.Remove(issued.Dequeue());
        }
        return json.Serialize(new{items=result});
    }
    void AssignDevice(Profile f,Profile old,Data d,bool rotate,string ticket){
        f.history=old==null?new List<Revision>():old.history??new List<Revision>();
        f.deviceName=old==null?"":old.deviceName;
        f.mac=old==null?"":old.mac;
        if(ticket!=null){
            DeviceDraft draft;
            if(!Engines.IsFingerprint(f.engine)||(old!=null&&!rotate)||!drafts.TryGetValue(ticket,out draft)||
                d.profiles.Any(x=>x.seed==draft.seed))
                throw new Exception("预览已失效，请重新生成后保存。");
            f.seed=draft.seed;f.deviceName=draft.deviceName;f.mac=draft.mac;
        }else{
            Fingerprint.Assign(f,old,d,rotate);
            if(Engines.IsFingerprint(f.engine)&&(old==null||rotate)){
                var device=new DeviceDraft(f.seed);
                f.deviceName=device.deviceName;f.mac=device.mac;
            }
        }
        f.Check(d);
        if(f.localName!="")f.deviceName=f.localName;
        else if(old!=null&&old.localName!=""&&!rotate)f.deviceName=new DeviceDraft(f.seed).deviceName;
        if(f.localMac!="")f.mac=f.localMac=f.localMac.ToUpperInvariant();
        else if(old!=null&&old.localMac!=""&&!rotate)f.mac=new DeviceDraft(f.seed).mac;
        var now=Revision.Capture(f,"");
        var prior=old==null?null:Revision.Capture(old,"");
        if(prior==null||json.Serialize(prior)!=json.Serialize(now)){
            if(prior!=null&&f.history.Count==0){prior.time="升级前";f.history.Add(prior);}
            now.time=Now();f.history.Insert(0,now);
            f.history=f.history.Take(10).ToList();
        }
    }
}
