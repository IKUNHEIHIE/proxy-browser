using System;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Route {
    internal static string Base64(string encoded){
        try{
            var s=encoded.Trim().Replace('-','+').Replace('_','/');
            return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'=')));
        }catch{throw new Exception("Base64 分享内容无效。");}
    }
    // Standard Base64 can include '/', which Uri would interpret as a path
    // delimiter. Separate encoded credentials before parsing the endpoint.
    static string[] SocksAccount(ref string link){
        if(link.StartsWith(@"socks\://",StringComparison.OrdinalIgnoreCase)||
           link.StartsWith(@"socks5\://",StringComparison.OrdinalIgnoreCase))
            link=link.Remove(link.IndexOf('\\'),1);
        if(!link.StartsWith("socks://",StringComparison.OrdinalIgnoreCase)&&
           !link.StartsWith("socks5://",StringComparison.OrdinalIgnoreCase))return null;
        int start=link.IndexOf(':')+3;
        int end=link.IndexOfAny(new[]{'?','#'},start);
        if(end<0)end=link.Length;
        int at=link.IndexOf('@',start,end-start);
        if(at<0)return null;
        const string invalid="SOCKS5 认证格式无效。请使用 user:password 或其 Base64 编码，再接 @主机:端口。";
        if(at==start||link.LastIndexOf('@',end-1,end-start)!=at)throw new Exception(invalid);
        string raw=link.Substring(start,at-start);
        if(raw.Contains(":"))return null; // Keep ordinary URI escaping and password colons.
        string encoded=Decode(raw);
        if(encoded.Any(Char.IsWhiteSpace))throw new Exception(invalid);
        string account;
        try{account=Base64(encoded);}
        catch(Exception){throw new Exception(invalid);}
        var parts=account.Split(new[]{':'},2);
        if(parts.Length!=2||parts[0].Length==0||parts[1].Length==0||account.Any(Char.IsControl))
            throw new Exception(invalid);
        link=link.Remove(start,at+1-start);
        return parts;
    }
    void Shadowsocks(string link){
        var split=link.Substring(5).Split(new[]{'#'},2);
        var raw=split[0];
        if(raw.Contains("?"))throw new Exception("Shadowsocks 暂不支持插件或查询参数。");
        int at=raw.LastIndexOf('@');
        if(at<0){raw=Base64(Decode(raw));at=raw.LastIndexOf('@');}
        if(at<=0)throw new Exception("Shadowsocks 缺少认证信息。");
        var account=Decode(raw.Substring(0,at));
        if(!account.Contains(":"))account=Base64(account);
        var parts=account.Split(new[]{':'},2);
        Uri server;
        if(parts.Length!=2||parts[1].Length==0||!Uri.TryCreate("ss://"+raw.Substring(at+1),UriKind.Absolute,out server)||
            server.Host.Length==0||server.Port<1||server.UserInfo!=""||server.AbsolutePath.Trim('/')!="")
            throw new Exception("Shadowsocks 链接格式错误。");
        string method=parts[0].ToLowerInvariant();
        if(!new[]{"aes-128-gcm","aes-256-gcm","chacha20-ietf-poly1305","chacha20-poly1305","xchacha20-ietf-poly1305",
            "2022-blake3-aes-128-gcm","2022-blake3-aes-256-gcm","2022-blake3-chacha20-poly1305"}.Contains(method))
            throw new Exception("请使用支持的 Shadowsocks AEAD 或 2022 加密方式。");
        address=server.Host+":"+server.Port;label=split.Length==2?Decode(split[1]):address;
        kind="Shadowsocks · "+method;
        outbound["protocol"]="shadowsocks";
        outbound["settings"]=new{servers=new[]{new{address=server.DnsSafeHost,port=server.Port,method,password=parts[1]}}};
    }
    static string VMess(string link,out string cipher){
        Dictionary<string,string> d;
        try{d=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(Base64(link.Substring(8).Split('#')[0]));}
        catch{throw new Exception("请使用 VMess Base64 JSON 分享链接。");}
        if(d==null)throw new Exception("VMess 配置为空。");
        Func<string,string,string> get=(key,fallback)=>d.ContainsKey(key)&&!String.IsNullOrEmpty(d[key])?d[key]:fallback;
        string host=get("add",""),net=get("net","tcp").ToLowerInvariant();
        int port;
        if(Uri.CheckHostName(host)==UriHostNameType.Unknown||!Int32.TryParse(get("port",""),out port)||port<1||port>65535)
            throw new Exception("VMess 地址或端口无效。");
        if(get("aid","0")!="0")throw new Exception("仅支持 alterId 为 0 的 VMess AEAD。");
        cipher=get("scy","auto").ToLowerInvariant();
        if(!new[]{"auto","aes-128-gcm","chacha20-poly1305"}.Contains(cipher))throw new Exception("不支持该 VMess 加密方式。");
        var q=HttpUtility.ParseQueryString("");
        q["type"]=net;q["security"]=get("tls","none");
        q["allowInsecure"]=get("allowInsecure","0");q["insecure"]=get("insecure","0");
        string type=get("type","none");
        if(net=="grpc"){
            q["serviceName"]=get("serviceName",get("path",""));q["authority"]=get("authority",get("host",""));
            q["mode"]=type=="multi"?"multi":"gun";
        }else{
            q["headerType"]=type;q["path"]=get("path","/");q["host"]=get("host","");
        }
        foreach(var k in new[]{"alpn","fp","sni"})if(get(k,"")!="")q[k]=d[k];
        if(host.Contains(":")&&!host.StartsWith("["))host="["+host+"]";
        return "vmess://"+Uri.EscapeDataString(get("id",""))+"@"+host+":"+port+"?"+q.ToString()+"#"+Uri.EscapeDataString(get("ps",""));
    }
}
