using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class Subscription {
    public string id,name,secret,updated;
    public object Public(){return new{id,name,updated};}
    internal static bool PublicAddress(IPAddress ip){
        var b=ip.GetAddressBytes();
        if(b.Length!=4)return false;
        int a=b[0],c=b[1];
        return a!=0&&a!=10&&a!=127&&a<224&&!(a==100&&c>=64&&c<=127)&&!(a==169&&c==254)&&
            !(a==172&&c>=16&&c<=31)&&!(a==192&&(c==0||c==168||c==88))&&
            !(a==198&&(c==18||c==19||c==51))&&!(a==203&&c==0&&b[2]==113);
    }
    internal static Uri Validate(string raw){
        Uri u;
        if(String.IsNullOrWhiteSpace(raw)||raw.Length>4096||raw.Any(Char.IsControl)||raw.Contains("\\")||
            !Uri.TryCreate(raw,UriKind.Absolute,out u)||u.Scheme!="https"||u.UserInfo!=""||u.Fragment!=""||
            u.HostNameType!=UriHostNameType.Dns||!u.Host.Contains(".")||u.Port<1)
            throw new Exception("请使用公网 HTTPS 域名订阅地址，不含用户信息或片段。");
        return u;
    }
    public string Download(){
        var u=Validate(Node.Unprotect(secret));
        try{
            // Pin the validated address. Send the URL on stdin so tokens stay out of process lists.
            var host=u.IdnHost;
            if(!System.Text.RegularExpressions.Regex.IsMatch(host,@"\A[a-zA-Z0-9.-]+\z"))throw new InvalidDataException();
            var ip=Dns.GetHostAddresses(host).First(PublicAddress);
            string args="--disable --silent --globoff --fail --proxy \"\" --proto =https --max-time 20 --max-filesize 1048576 "+
                "--resolve "+host+":"+u.Port+":"+ip+" --write-out \"\\n%{http_code}\" --config -";
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"curl.exe"),args){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
            info.EnvironmentVariables.Remove("SSLKEYLOGFILE");
            using(var p=Process.Start(info)){
                try{
                    p.BeginErrorReadLine();
                    var url=new UriBuilder(u){Host=host}.Uri.AbsoluteUri;
                    if(url.Any(ch=>ch<33||ch>126||ch=='"'||ch=='\\'))throw new InvalidDataException();
                    p.StandardInput.WriteLine("url = \""+url+"\"");p.StandardInput.Close();
                    using(var sr=new StreamReader(p.StandardOutput.BaseStream,new UTF8Encoding(false,true))){
                        var buf=new char[1048581];
                        int n=sr.ReadBlock(buf,0,buf.Length);
                        if(n>=buf.Length||!p.WaitForExit(22000)||p.ExitCode!=0)throw new InvalidDataException();
                        string result=new string(buf,0,n);
                        if(!result.EndsWith("\n200",StringComparison.Ordinal))throw new InvalidDataException();
                        return result.Substring(0,n-4);
                    }
                }finally{if(!p.HasExited)p.Kill();}
            }
        }catch{throw new Exception("订阅读取失败。请检查公网 IPv4、HTTPS 证书、系统 curl 和地址。仅接收 1 MiB 内的直接响应。");}
    }
}

partial class Workspace {
    int importing;
    public bool Importing{get{return Interlocked.CompareExchange(ref importing,0,0)!=0;}}
    string ImportNodes(Request q,JavaScriptSerializer parser){
        if(Interlocked.CompareExchange(ref importing,1,0)!=0)throw new Exception("已有代理导入任务正在执行。");
        try{
            Subscription sub=null;
            string text=(q.link??"").Trim();
            if(q.op=="subscribe"){
                string name=(q.name??"").Trim();
                Subscription.Validate(text);
                if(name.Length<1||name.Length>60||name.Any(Char.IsControl))throw new Exception("请输入 1 至 60 字的订阅名称。");
                sub=new Subscription{id=Id(),name=name,secret=Node.Protect(text)};
            }else if(q.op=="syncSubscription"){
                lock(this)sub=data.subscriptions.Find(x=>x.id==q.id);
                if(sub==null)throw new Exception("订阅已移除。");
            }
            if(sub!=null)text=sub.Download().Trim();
            if(text.Length>1048576||text.Length==0)throw new Exception("请输入不超过 1 MiB 的分享内容。");
            if(!text.Contains("://"))text=Route.Base64(String.Concat(text.Where(c=>!Char.IsWhiteSpace(c))));
            var lines=text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(v=>v.Trim()).Where(v=>v!="").ToArray();
            if(lines.Length==0||lines.Length>200)throw new Exception("每次导入 1 至 200 条链接。");
            HashSet<string> known;
            lock(this)known=new HashSet<string>(data.nodes.Select(n=>n.Link().Split('#')[0]));
            var pending=new List<Node>();
            var failed=new List<int>();
            for(int i=0;i<lines.Length;i++){
                string key=lines[i].Split('#')[0];
                if(known.Contains(key))continue;
                var node=new Node{id=Id()};
                try{
                    node.Set(lines[i]);
                    if(String.IsNullOrWhiteSpace(node.name)||node.name.Length>80||node.name.Any(Char.IsControl))throw new InvalidDataException();
                    known.Add(key);pending.Add(node);
                }catch{failed.Add(i+1);}
            }
            if(failed.Count==lines.Length)throw new Exception("没有可新增的有效节点。请检查内核与链接，第 "+String.Join("、",failed.Take(8))+" 行校验失败。");
            lock(this){
                var d=json.Deserialize<Data>(json.Serialize(data));
                if(sub!=null){
                    if(q.op=="subscribe")d.subscriptions.Add(sub);
                    var rec=d.subscriptions.Find(x=>x.id==sub.id);
                    if(rec==null)throw new Exception("订阅已移除，本次未导入。");
                    rec.updated=Now();
                }
                known=new HashSet<string>(d.nodes.Select(n=>n.Link().Split('#')[0]));
                int added=0;
                foreach(var n in pending)if(known.Add(n.Link().Split('#')[0])){d.nodes.Add(n);added++;}
                if(added>0||sub!=null)Save(d);
                return parser.Serialize(new{msg="新增 "+added+" 个节点，跳过 "+(lines.Length-added-failed.Count)+" 条重复链接。",
                    warnings=failed.Count==0?null:new[]{"校验失败 "+failed.Count+" 条，行号 "+String.Join("、",failed.Take(12))+(failed.Count>12?"…":"")}});
            }
        }finally{Interlocked.Exchange(ref importing,0);}
    }
}
