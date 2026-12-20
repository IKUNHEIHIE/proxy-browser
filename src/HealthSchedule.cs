using System;
using System.Linq;
using System.Threading;

partial class Workspace {
    DateTime nextHealth;
    volatile bool checking;
    bool paused;
    int checkRevision;
    string lastHealth="";
    public bool Checking{get{return checking;}}
    object HealthState(){
        return new{checking,checkRevision,lastHealth,next=data.networkOptions.interval==0?"":nextHealth.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")};
    }
    internal void TickHealth(DateTime utc,bool visible=true){
        lock(this){
            paused=!visible;
            if(paused)return;
            var settings=data.networkOptions;
            if(checking||settings.interval==0||utc<nextHealth||Connectivity.Active||XrayManager.Active)return;
            nextHealth=utc.AddMinutes(settings.interval);
            if(data.nodes.Count==0)return;
            var nodes=data.nodes.ToArray();
            checking=true;
            ThreadPool.QueueUserWorkItem(_=>{
                int count=0,failed=0;
                try{
                    foreach(var node in nodes){
                        lock(this){
                            if(paused||data.networkOptions.interval!=settings.interval||XrayManager.Active)break;
                            if(!data.nodes.Any(n=>n.id==node.id&&n.secret==node.secret))continue;
                        }
                        try{
                            var result=Connectivity.Check(node);
                            lock(this)SaveCheck(node,result);
                            count++;
                            if(!result.ok)failed++;
                        }catch{ /* Busy, removed, edited or unavailable. Leave the prior result intact. */ }
                    }
                }finally{
                    lock(this){
                        checking=false;
                        lastHealth=Now()+" · 已测 "+count+" / "+nodes.Length+"，未通过 "+failed;
                        nextHealth=DateTime.UtcNow.AddMinutes(data.networkOptions.interval);
                    }
                }
            });
        }
    }
    void SaveCheck(Node selected,ProbeResult result){
        if(!data.nodes.Any(n=>n.id==selected.id&&n.secret==selected.secret))
            throw new Exception("代理已变更，请重新测试。");
        var next=json.Deserialize<Data>(json.Serialize(data));
        var current=next.nodes.Find(n=>n.id==selected.id);
        current.checks.Insert(0,result);
        current.checks=current.checks.Take(10).ToList();
        Save(next);
        checkRevision++;
    }
}
