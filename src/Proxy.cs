using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

class Node {
    public string id, name, kind, address, secret;
    public List<ProbeResult> checks=new List<ProbeResult>();
    public object Public() { return new {id,name,kind,address,checks}; }
    public static string Protect(string link){
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(link),null,DataProtectionScope.CurrentUser));
    }
    public string Link() {return Unprotect(secret);}
    public static string Unprotect(string secret) {
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(secret),null,DataProtectionScope.CurrentUser));
    }
    public void Set(string link) {
        var parsed = new Route(link);
        Core.Validate(parsed);
        kind=parsed.kind; address=parsed.address;
        secret=Protect(link);checks.Clear();
        if(String.IsNullOrWhiteSpace(name)) name=parsed.label;
    }
}

partial class Route {
    public string label,kind,address;
    public Map outbound = new Map();
    static string Decode(string v){return Uri.UnescapeDataString(v);}
    public Route(string link) {
        Uri u;
        if(String.IsNullOrWhiteSpace(link) || link.Length>8192 || link.Any(Char.IsControl))throw new Exception("分享链接过长或含无效字符。");
        string cipher=null;
        if(link.StartsWith("ss://",StringComparison.OrdinalIgnoreCase)){Shadowsocks(link);return;}
        if(link.StartsWith("vmess://",StringComparison.OrdinalIgnoreCase))link=VMess(link,out cipher);
        var encodedAccount=SocksAccount(ref link);
        if(
           !Uri.TryCreate(link,UriKind.Absolute,out u) || u.Port<1 || u.Port>65535 ||
           String.IsNullOrEmpty(u.Host) || (u.AbsolutePath!="/" && u.AbsolutePath!=""))
            throw new Exception("链接格式错误，请检查协议、主机与端口。");
        string host=u.DnsSafeHost;
        address=u.Host+":"+u.Port;
        label=u.Fragment.Length>1?Decode(u.Fragment.Substring(1)):address;
        var q=HttpUtility.ParseQueryString(u.Query);
        string proto=u.Scheme;
        if(proto=="http" || proto=="socks" || proto=="socks5"){
            if(q.Count>0)throw new Exception("HTTP 与 SOCKS5 链接不支持查询参数。");
            kind=proto=="http"?"HTTP":"SOCKS5";
            var server=new Map{{"address",host},{"port",u.Port}};
            if(encodedAccount!=null){
                server["users"]=new[]{new {user=encodedAccount[0],pass=encodedAccount[1]}};
            }else if(u.UserInfo.Length>0){
                var parts=u.UserInfo.Split(new[]{':'},2);
                if(parts.Length<2 || parts[0].Length==0)throw new Exception("认证格式应为 user:password@host:port。");
                server["users"]=new[]{new {user=Decode(parts[0]), pass=Decode(parts[1])}};
            }
            outbound["protocol"]=proto=="http"?"http":"socks";
            outbound["settings"]=new{servers=new[]{server}};
            return;
        }
        if(proto!="vless" && proto!="trojan" && cipher==null) throw new Exception("支持 VLESS、Trojan、VMess、Shadowsocks、HTTP 与 SOCKS5。");
        foreach(var alias in new[]{new[]{"publicKey","pbk"},new[]{"shortId","sid"},new[]{"serverName","sni"},new[]{"fingerprint","fp"},new[]{"spiderX","spx"},new[]{"network","type"}}){
            if(q[alias[0]]==null)continue;
            if(q[alias[1]]!=null||q.GetValues(alias[0]).Length!=1)throw new Exception("分享参数重复。");
            q[alias[1]]=q[alias[0]];q.Remove(alias[0]);
        }
        string mode=(q["security"]??(proto=="trojan"?"tls":"")).ToLowerInvariant();
        string net=(q["type"]??"tcp").ToLowerInvariant();
        if(net=="tcp")net="raw";
        if(net=="websocket")net="ws";
        if(net=="splithttp")net="xhttp";
        if(cipher!=null&&mode!="tls"&&mode!="none")throw new Exception("VMess 仅支持 TLS 或 AEAD 直传。");
        if(cipher==null&&mode!="reality" && mode!="tls")throw new Exception("仅支持带 REALITY 或 TLS 的节点。");
        if(!new[]{"raw","ws","grpc","xhttp","httpupgrade"}.Contains(net))throw new Exception("传输仅支持 TCP、WS、gRPC、HTTPUpgrade 和 XHTTP。");
        if(String.IsNullOrEmpty(u.UserInfo))throw new Exception("缺少节点身份信息。");
        var allowed=new[]{"security","type","sni","fp","pbk","sid","spx","flow","encryption","path","host","mode","serviceName","alpn","headerType","authority","allowInsecure","insecure","pqv","remark"};
        if(q.AllKeys.Any(k=>!allowed.Contains(k) || q.GetValues(k).Length!=1))throw new Exception("包含未支持或重复的分享参数，请核对节点链接。");
        if((q["headerType"]??"none")!="none" || new[]{"allowInsecure","insecure"}.Any(k=>!new[]{"0","false"}.Contains((q[k]??"0").ToLowerInvariant())))
            throw new Exception("不支持该请求头类型或跳过证书校验。");
        var settings=new Map{{"address",host},{"port",u.Port}};
        if(cipher!=null){
            Guid id;
            if(!Guid.TryParseExact(Decode(u.UserInfo),"D",out id))throw new Exception("VMess 需要有效的 UUID。");
            settings=new Map{{"vnext",new[]{new{address=host,port=u.Port,users=new[]{new{id=id.ToString(),alterId=0,security=cipher}}}}}};
        }else if(proto=="vless"){
            Guid uuid;
            if(!Guid.TryParseExact(Decode(u.UserInfo),"D",out uuid)) throw new Exception("VLESS 需要有效的 UUID。");
            settings["id"]=uuid.ToString();
            settings["encryption"]=q["encryption"]??"none";
            string flow=q["flow"]??"";
            if(flow!="" && (flow!="xtls-rprx-vision" || net!="raw"))throw new Exception("当前仅 TCP 支持 xtls-rprx-vision。");
            settings["flow"]=flow;
        }else settings["password"]=Decode(u.UserInfo);
        var stream=new Map{{"security",mode},{"network",net}};
        if(mode=="reality"){
            string sid=q["sid"]??"";
            if(String.IsNullOrWhiteSpace(q["sni"]) || !Regex.IsMatch(q["pbk"]??"","^[A-Za-z0-9_-]{43}$") ||
                !Regex.IsMatch(sid,"^(?:[0-9a-fA-F]{2}){0,8}$"))
                throw new Exception("请核对 REALITY 的 sni、pbk 与 sid。");
            var reality=new Map{{"serverName",q["sni"]},{"password",q["pbk"]},{"shortId",sid},{"fingerprint",q["fp"]??"chrome"},{"spiderX",q["spx"]??"/"}};
            if(!String.IsNullOrEmpty(q["pqv"]))reality["mldsa65Verify"]=q["pqv"];
            stream["realitySettings"]=reality;
        }else if(mode=="tls"){
            var tls=new Map{{"serverName",q["sni"]??host}};
            if(q["fp"]!=null)tls["fingerprint"]=q["fp"];
            if(q["alpn"]!=null)tls["alpn"]=q["alpn"].Split(',');
            stream["tlsSettings"]=tls;
        }
        if(net=="httpupgrade")stream["httpupgradeSettings"]=new{path=q["path"]??"/",host=q["host"]??""};
        if(net=="ws")stream["wsSettings"]=new{path=q["path"]??"/",host=q["host"]??""};
        if(net=="grpc")stream["grpcSettings"]=new{serviceName=q["serviceName"]??"",authority=q["authority"]??"",multiMode=q["mode"]=="multi"};
        if(net=="xhttp")stream["xhttpSettings"]=new{path=q["path"]??"/",host=q["host"]??"",mode=q["mode"]??"auto"};
        outbound["protocol"]=proto;
        outbound["settings"]=settings;
        outbound["streamSettings"]=stream;
        kind=(cipher==null?proto.ToUpperInvariant():"VMess")+" · "+(mode=="none"?"AEAD":mode.ToUpperInvariant())+" / "+(net=="raw"?"TCP":net.ToUpperInvariant());
    }
    public string Config(int port,string pass,UdpLink link=null){
        var inbounds=new List<object>{new{listen="127.0.0.1",port,protocol="socks",settings=new{auth="password",accounts=new[]{new{user="islet",pass}},udp=false}}};
        if(link!=null)inbounds.Add(link.Inbound());
        var obj=new {log=new{loglevel="none"},inbounds,outbounds=new[]{outbound}};
        return new JavaScriptSerializer().Serialize(obj);
    }
}

class Core : IDisposable {
    public static string Exe{get{return XrayManager.Current;}}
    public static string Version="未找到内核";
    public int port;
    Process p;
    LocalGate gate;
    UdpLink udp;
    internal object TurnCounters(){return udp==null||udp.turn==""?null:udp.Counters();}
    internal TcpClient ProbeChannel(){return udp==null?null:udp.Open(p,true);}
    public void Bind(Process proc){gate.Bind(proc);}
    public bool Alive {get{return p!=null&&!p.HasExited;}}
    static Process Start(string args,string json){
        var exe=XrayManager.Verified();
        var info=new ProcessStartInfo(exe,args){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        var proc=Process.Start(info);
        try{
            proc.BeginErrorReadLine();
            if(json!=null){
                proc.BeginOutputReadLine();
                var bytes=Encoding.UTF8.GetBytes(json);
                proc.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
            }
            proc.StandardInput.Close();
            return proc;
        }catch{Stop(proc);throw;}
    }
    static void Stop(Process proc){
        if(proc==null)return;
        try{if(!proc.HasExited){proc.Kill();proc.WaitForExit(2000);}}catch{}finally{proc.Dispose();}
    }
    public static void Inspect(){
        try{Version=XrayManager.Inspect();}catch{Version="Xray 校验失败";}
    }
    public static void Validate(Route r){
        var proc=Start("run -test -config stdin:",r.Config(50111,Guid.NewGuid().ToString("N")));
        try{
            if(!proc.WaitForExit(6000)||proc.ExitCode!=0) throw new Exception("Xray 配置校验未通过，请检查节点参数及内核版本。");
        }finally{Stop(proc);}
    }
    public Core(Route r,bool probe=false,string turn=""){
        bool supported=(string)r.outbound["protocol"]!="http";
        if(!String.IsNullOrEmpty(turn)&&!supported)throw new Exception("HTTP 节点不支持 TURN / UDP，请更换节点。");
        for(int i=0;i<3;i++){
            var listener=new TcpListener(IPAddress.Loopback,0);
            listener.Start();port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
            var password=Guid.NewGuid().ToString("N");
            udp=supported&&(probe||!String.IsNullOrEmpty(turn))?new UdpLink(port,turn):null;
            p=Start("run -config stdin:",r.Config(port,password,udp));
            try{
                for(int n=0;n<60&&!p.HasExited;n++){
                    Thread.Sleep(50);
                    try{
                        using(var client=new TcpClient()){
                            var ar=client.BeginConnect(IPAddress.Loopback,port,null,null);
                            if(!ar.AsyncWaitHandle.WaitOne(100))continue;
                            client.EndConnect(ar);
                            client.ReceiveTimeout=800;
                            var stream=client.GetStream();
                            stream.Write(new byte[]{5,1,2},0,3);
                            if(stream.ReadByte()==5 && stream.ReadByte()==2 && !p.HasExited){
                                if(LocalGate.Owner(port,((IPEndPoint)client.Client.LocalEndPoint).Port)!=p.Id)continue;
                                var credentials=LocalGate.Credentials(password);
                                stream.Write(credentials,0,credentials.Length);
                                if(stream.ReadByte()!=1||stream.ReadByte()!=0)continue;
                                gate=new LocalGate(p,port,password,udp);port=gate.port;return;
                            }
                        }
                    }catch(SocketException){}catch(IOException){}
                }
            }catch{Dispose();throw;}
            Dispose();
        }
        throw new Exception("Xray 本地 SOCKS5 入口启动失败，未启动浏览器。");
    }
    public void Dispose(){if(gate!=null)gate.Dispose();Stop(p);p=null;}
}
