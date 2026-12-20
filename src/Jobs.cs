using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

partial class Workspace {
    readonly Dictionary<string,string> jobs=new Dictionary<string,string>();
    readonly Dictionary<string,string> notices=new Dictionary<string,string>();
    readonly Queue<Action> starts=new Queue<Action>(),copies=new Queue<Action>();
    int starting,copying;
    bool maintaining;
    public bool HasWork {get{lock(this)return jobs.Count>0||running.Count>0||maintaining;}}
    bool InUse(string id){return running.ContainsKey(id)||jobs.ContainsKey(id);}
    void Enqueue(bool start,Action action){
        var queue=start?starts:copies;
        queue.Enqueue(action);
        if(start?starting>=2:copying>=1)return;
        if(start)starting++;else copying++;
        new Thread(()=>{
            while(true){
                Action next;
                lock(this){
                    if(queue.Count==0){if(start)starting--;else copying--;return;}
                    next=queue.Dequeue();
                }
                next();
            }
        }){IsBackground=true}.Start();
    }
    static string Failure(Exception e){
        return e.GetType()==typeof(Exception)?e.Message:
            e is System.Security.Cryptography.CryptographicException||e is InvalidDataException||e is EndOfStreamException?
            "资料校验失败，请检查快照完整性和 Windows 用户。":"请检查文件占用、权限和磁盘空间。";
    }
    // A previous manager may have stopped while Chromium was still alive.
    // A stale PID never authorizes termination of any process.
    string Lease(string id){return Path.Combine(root,id+".pid");}
    void CheckLease(string id){
        string file=Lease(id);
        if(!File.Exists(file))return;
        string[] pair=File.ReadAllLines(file);
        int pid;long ticks;
        if(pair.Length!=2||!int.TryParse(pair[0],out pid)||!long.TryParse(pair[1],out ticks))
            throw new Exception("进程记录损坏，请核对环境后检查 "+id+".pid。");
        try{
            using(var p=Process.GetProcessById(pid)){
                if(!p.HasExited&&p.StartTime.ToUniversalTime().Ticks==ticks)
                    throw new Exception("上次启动的浏览器仍在运行，请先正常关闭窗口。");
            }
        }catch(ArgumentException){}
        File.Delete(file);
    }
    void ScheduleCopy(string id,string key,bool automatic){
        if(InUse(id))throw new Exception("请先关闭环境并等待当前任务完成。");
        bool restore=key!=null;
        jobs[id]=restore?"恢复中":"备份中";
        if(!automatic)notices.Remove(id);
        Enqueue(false,()=>{
            string result="";
            try{
                CheckLease(id);
                Snapshots.RecoverSwap(root,id);
                if(restore)result=Snapshots.Restore(root,id,key);
                else {
                    for(int attempt=0;;attempt++){
                        try{Snapshots.Backup(root,id);break;}
                        catch(IOException e){
                            // Chromium helpers can briefly hold files after the main process exits.
                            int code=e.HResult&65535;
                            if(attempt>=3||(code!=32&&code!=33&&code!=2&&code!=3))throw;
                            Thread.Sleep(300<<attempt);
                        }
                    }
                }
                if(!automatic&&!restore)result="已创建加密快照";
            }catch(Exception e){
                result=(restore?"恢复失败 · ":"备份失败 · ")+Failure(e);
            }
            finally{lock(this){jobs.Remove(id);if(result!="")notices[id]=result;}}
        });
    }
    static bool CanUpgrade(Profile p){
        Version old;
        return !p.trash&&p.engine.StartsWith("CMX ",StringComparison.Ordinal)&&
            Version.TryParse(p.engine.Substring(4),out old)&&old.Revision>=0&&old<new Version(Engines.FpVersion);
    }
    string Upgrade(string id,string source){
        var f=data.profiles.Find(p=>p.id==id);
        if(f==null||!CanUpgrade(f)||f.engine!=source||maintaining||InUse(id))
            throw new Exception("版本已变化、环境在使用或没有可升级的版本。");
        maintaining=true;
        jobs[id]="升级中";notices.Remove(id);
        Enqueue(false,()=>{
            try{
                CheckLease(id);
                Snapshots.RecoverSwap(root,id);
                Engines.PathFor(Engines.FpKey);
                Engines.VerifyFingerprintEngine(Engines.FpKey);
                if(Directory.Exists(Path.Combine(root,"profiles",id)))Snapshots.Backup(root,id);
                lock(this){
                    var next=json.Deserialize<Data>(json.Serialize(data));
                    var updated=next.profiles.Single(p=>p.id==id);
                    if(updated.engine!=source)throw new Exception("原内核绑定已变化。");
                    updated.engine=Engines.FpKey;
                    updated.Check(next);
                    Save(next);
                    notices[id]="已升级至 "+Engines.FpKey+"，原内核目录保留。";
                }
            }catch(Exception e){lock(this)notices[id]="升级失败 · "+Failure(e);}
            finally{lock(this){maintaining=false;jobs.Remove(id);}}
        });
        return json.Serialize(new{msg="已排队，校验内核并为已有资料创建快照后再升级。"});
    }
    void ScheduleStart(Profile f,Data saved,string op){
        string id=f.id;
        jobs[id]="排队中";notices.Remove(id);
        Enqueue(true,()=>{
            Browser b=null;
            try{
                lock(this)jobs[id]="启动中";
                CheckLease(id);
                Snapshots.RecoverSwap(root,id);
                f.Check(saved);
                string page=op=="extensions"?(f.engine=="Edge"?"edge":"chrome")+"://extensions/":null;
                b=new Browser(f,saved.nodes.Find(n=>n.id==f.proxy),root,page,op=="inspect",saved.networkOptions.enabled);
                WriteAtomic(Lease(id),b.proc.Id+"\n"+b.proc.StartTime.ToUniversalTime().Ticks,null);
                lock(this){
                    running[id]=b;b=null;
                    var current=data.profiles.Single(x=>x.id==id);
                    current.last=Now();
                    try{Save(data);}catch{notices[id]="已启动，但最近打开时间保存失败。";}
                    var locale=running[id].locale;
                    if(locale!=null&&locale.warning!="")notices[id]=locale.warning;
                    reports.Remove(id);
                    if(!f.skipNetwork&&saved.networkOptions.enabled&&data.networkOptions.enabled){
                        try{StartNetwork(id,running[id],true);}catch{notices[id]="网络检测不可用。";}
                    }
                    Compare(running.Keys);
                }
            }catch(Exception e){
                if(b!=null){Browser.StopFailed(b.proc);try{b.Dispose();}catch{}}
                lock(this)notices[id]="启动失败 · "+Failure(e);
            }finally{lock(this)jobs.Remove(id);}
        });
    }
    public void Reap(){
        lock(this){
            foreach(var id in running.Keys.ToArray()){
                var b=running[id];
                if(jobs.ContainsKey(id)||b.Alive)continue;
                bool clean=b.proc.ExitCode==0&&!b.forced;
                running.Remove(id);
                reports.Remove(id);
                Compare(running.Keys);
                if(!clean)notices[id]="浏览器异常退出，未生成自动快照。可在备份与恢复中检查历史版本。";
                jobs[id]="清理中";
                ThreadPool.QueueUserWorkItem(_=>{
                    try{b.Dispose();File.Delete(Lease(id));}
                    catch{lock(this)notices[id]="退出清理失败，请检查浏览器和代理进程。";}
                    finally{
                        lock(this){
                            jobs.Remove(id);
                            if(clean&&data.autoBackup)ScheduleCopy(id,null,true);
                        }
                    }
                });
            }
        }
    }
    string QueueLaunch(Request q){
        var ids=(q.ids??new[]{q.id}).Distinct().ToArray();
        if(ids.Length==0||ids.Length>5)throw new Exception("每次请选择 1 至 5 个环境。");
        var rows=ids.Select(id=>data.profiles.Find(f=>f.id==id&&!f.trash)).ToArray();
        if(rows.Any(f=>f==null))throw new Exception("未找到选中的环境。");
        if(maintaining&&rows.Any(f=>f.engine==Engines.FpKey))throw new Exception("请等待 Chromix 维护完成。");
        int count=0;
        foreach(var row in rows){
            if(InUse(row.id))continue;
            // Check() normalizes the profile and its group. Give each worker a private view.
            var saved=new Data{networkOptions=data.networkOptions,nodes=data.nodes,groups=new List<string>(data.groups)};
            ScheduleStart(row.LaunchCopy(),saved,q.op);count++;
        }
        return json.Serialize(new{msg=count==0?"环境已运行或正在处理任务":"已排队 "+count+" 个环境"+(count<ids.Length?"，其余环境正在使用":"")});
    }
}
