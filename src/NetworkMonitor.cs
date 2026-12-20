using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

class NetworkOptions {
    public bool enabled=true,dns=true,rtc=true;
    public int interval;
    public bool Valid(){return new[]{0,5,15,30,60,120}.Contains(interval);}
}
class ExitRecord {
    public string v4="",v6="",time4="",time6="";
    public ExitRecord Copy(){return (ExitRecord)MemberwiseClone();}
    public void Update(NetworkReading r){
        if(r.v4!=""){v4=r.v4;time4=r.time;}
        if(r.v6!=""){v6=r.v6;time6=r.time;}
    }
    public string Change(NetworkReading r){
        var labels=new List<string>();
        if(v4!=""&&r.v4!=""&&v4!=r.v4)labels.Add("IPv4 已变化 · "+v4+" → "+r.v4);
        if(v6!=""&&r.v6!=""&&v6!=r.v6)labels.Add("IPv6 已变化 · "+v6+" → "+r.v6);
        return String.Join("\n",labels);
    }
}
class NetworkStatus {
    public object turn;
    public NetworkReading sample;
    public ExitRecord previous;
    public string changed="",warning="";
    public bool pending;
    public string[] duplicates=new string[0];
    public string[] historical=new string[0];
    internal string alerted="";
}
partial class Workspace {
    readonly Dictionary<string,ExitRecord> exits=new Dictionary<string,ExitRecord>();
    readonly Dictionary<string,NetworkStatus> reports=new Dictionary<string,NetworkStatus>();
    internal Action<string> WarnChange;
    void LoadExits(){
        foreach(var entry in data.exits){
            try{
                var x=json.Deserialize<ExitRecord>(Node.Unprotect(entry.Value));
                if(x!=null&&(x.v4==""||NetworkReading.Address(x.v4,4)==x.v4)&&(x.v6==""||NetworkReading.Address(x.v6,6)==x.v6))
                    exits[entry.Key]=x;
            }catch{notices[entry.Key]="旧出口记录无法读取，本次将重新建立基准。";}
        }
    }
    static bool Same(NetworkReading x,NetworkReading y){
        return y!=null&&(x.v4!=""&&x.v4==y.v4||x.v6!=""&&x.v6==y.v6);
    }
    // Only current samples from running sessions can be a live conflict.
    // Older observations are listed separately and are never called current.
    internal void Compare(IEnumerable<string> active){
        var live=new HashSet<string>(active);
        var profiles=data.profiles.Where(p=>!p.trash).ToArray();
        foreach(var pair in reports){
            var report=pair.Value;
            var x=report.sample;
            var now=new List<string>();var old=new List<string>();
            if(x!=null&&live.Contains(pair.Key)&&(x.v4!=""||x.v6!="")){
                foreach(var p in profiles){
                    if(p.id==pair.Key)continue;
                    NetworkStatus peer;ExitRecord prev;
                    if(live.Contains(p.id)&&reports.TryGetValue(p.id,out peer)&&Same(x,peer.sample))now.Add(p.name);
                    else if(!live.Contains(p.id)&&exits.TryGetValue(p.id,out prev)&&
                        (x.v4!=""&&x.v4==prev.v4||x.v6!=""&&x.v6==prev.v6))old.Add(p.name);
                }
            }
            report.duplicates=now.ToArray();report.historical=old.ToArray();
            var issues=new List<string>();
            if(report.changed!="")issues.Add(report.changed);
            if(now.Count>0)issues.Add("出口 IP 重复 · "+String.Join("、",now.Take(4)));
            if(old.Count>0)issues.Add("与历史出口相同 · "+String.Join("、",old.Take(4)));
            if(x!=null){
                if(x.rtcMismatch)issues.Add("WebRTC 暴露其他地址");
                if(x.udp=="different")issues.Add("节点 UDP 与网页出口不同");
                if(x.localV6&&data.profiles.Any(p=>p.id==pair.Key&&!String.IsNullOrEmpty(p.proxy)))issues.Add("IPv6 与本机地址相同");
                if(x.clientSubnet)issues.Add("DNS 查询携带客户端网段");
                if(x.dns=="split"||x.dnsOverlap)issues.Add("请核对 DNS 解析路径");
                if(x.error!="")issues.Add(x.error);
            }
            report.warning=String.Join("。",issues);
        }
    }
    internal NetworkStatus BeginSample(string id){
        ExitRecord previous;
        var state=new NetworkStatus{previous=exits.TryGetValue(id,out previous)?previous.Copy():new ExitRecord()};
        reports[id]=state;
        return state;
    }
    internal void RecordSample(string id,NetworkStatus state,NetworkReading sample){
        state.sample=sample;
        state.changed=state.previous.Change(sample);
        if(sample.v4==""&&sample.v6=="")return;
        ExitRecord old;
        var record=exits.TryGetValue(id,out old)?old.Copy():new ExitRecord();
        record.Update(sample);
        var next=json.Deserialize<Data>(json.Serialize(data));
        next.exits[id]=Node.Protect(json.Serialize(record));
        Save(next);
        exits[id]=record;
    }
    void StartNetwork(string id,Browser b,bool fresh){
        if(!data.networkOptions.enabled)throw new Exception("请先在网络检测设置中启用启动检测。");
        if(b.location==null)throw new Exception("请重启此环境以启用浏览器网络检测。");
        var state=fresh||!reports.ContainsKey(id)?BeginSample(id):reports[id];
        if(state.pending)throw new Exception("正在检测，请稍后查看。");
        state.pending=true;
        var options=data.networkOptions;
        ThreadPool.QueueUserWorkItem(_=>{
            bool savedEarly=false;
            Action<NetworkReading,bool> finish=(sample,complete)=>{
                string alert=null;
                lock(this){
                    Browser current;NetworkStatus latest;
                    if(!running.TryGetValue(id,out current)||current!=b||!b.Alive||
                        !reports.TryGetValue(id,out latest)||state!=latest||!data.networkOptions.enabled)return;
                    var copy=json.Deserialize<NetworkReading>(json.Serialize(sample));
                    if(sample.time=="")sample.time=Now();
                    copy.time=sample.time;
                    state.pending=!complete;
                    try{
                        if(savedEarly&&complete)state.sample=copy;
                        else {RecordSample(id,state,copy);savedEarly=!complete;}
                    }catch{copy.error="出口记录未能保存";state.sample=copy;}
                    Compare(running.Keys);
                    if(state.changed!=""&&state.changed!=state.alerted){
                        state.alerted=state.changed;
                        alert=data.profiles.Single(p=>p.id==id).name+"\n\n"+state.changed+"\n\n与此环境上次成功检测的出口不同，请核对网络设置。";
                    }
                }
                if(alert!=null&&WarnChange!=null)try{WarnChange(alert);}catch{}
            };
            try{
                bool udp=options.rtc&&b.probeUdp;
                Action<NetworkReading> annotate=reading=>{
                    reading.rtcMode=b.rtcMode;
                    if(b.rtcMode=="off")reading.rtc="off";
                    else if(options.rtc&&(b.rtcMode=="relay"||b.rtcMode=="udp"))reading.rtc="relay";
                    if(udp)reading.udp="pending";
                };
                var sample=b.location.Measure(options.dns,options.rtc&&(b.rtcMode=="native"||b.rtcMode=="tcp"),
                    early=>{annotate(early);finish(early,false);});
                annotate(sample);
                if(udp){
                    if(!savedEarly)finish(sample,false);
                    UdpProbe.Measure(b.core.ProbeChannel,sample,()=>{
                        lock(this){
                            Browser current;
                            return running.TryGetValue(id,out current)&&current==b&&b.Alive&&!b.Broken&&
                                data.networkOptions.enabled&&data.networkOptions.rtc;
                        }
                    });
                }
                finish(sample,true);
            }catch{lock(this){state.pending=false;state.warning="检测未完成，保留上次有效记录。";}}
        });
    }
    void UpdateTurnCounters(){
        foreach(var entry in running){
            NetworkStatus status;
            if(entry.Value.rtcMode=="udp"&&reports.TryGetValue(entry.Key,out status))
                status.turn=entry.Value.core.TurnCounters();
        }
    }
    string CheckNetwork(Request q){
        Browser b;
        if(!running.TryGetValue(q.id,out b)||!b.Alive)throw new Exception("请先打开该环境。");
        StartNetwork(q.id,b,false);
        return json.Serialize(new{msg="已开始在当前浏览器中检测。"});
    }
    string ConfigureNetwork(NetworkOptions settings){
        if(settings==null||!settings.Valid())throw new Exception("无效的检测间隔。");
        var next=json.Deserialize<Data>(json.Serialize(data));
        bool intervalChanged=settings.interval!=data.networkOptions.interval;
        next.networkOptions=settings;
        Save(next);
        if(!settings.enabled)reports.Clear();
        if(intervalChanged)nextHealth=DateTime.UtcNow.AddMinutes(settings.interval);
        return json.Serialize(new{msg="网络设置已保存。启动检测设置在下次打开环境时生效。"});
    }
    string ClearNetwork(){
        var next=json.Deserialize<Data>(json.Serialize(data));
        next.exits.Clear();
        Save(next);
        reports.Clear();exits.Clear();
        return json.Serialize(new{msg="已清除当前工作区的出口记录。"});
    }
}
