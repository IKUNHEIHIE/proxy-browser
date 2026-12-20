using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
class XrayTest{
    static void Assert(bool condition,string name){
        if(!condition)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void Reject(Action action,string name){
        try{action();}catch{Assert(true,name);return;}
        throw new Exception("Expected rejection: "+name);
    }
    static void SocksLinks(){
        var js=new JavaScriptSerializer();
        Func<string,string> encode=value=>Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        Action<string,string,string> check=(link,user,pass)=>{
            var route=new Route(link);
            var settings=js.Deserialize<Map>(js.Serialize(route.outbound["settings"]));
            var server=(Map)((System.Collections.IList)settings["servers"])[0];
            var account=(Map)((System.Collections.IList)server["users"])[0];
            Assert(route.kind=="SOCKS5"&&(string)route.outbound["protocol"]=="socks"&&
                (string)account["user"]==user&&(string)account["pass"]==pass,"SOCKS5 credentials round trip");
            Core.Validate(route);
        };
        string token=encode("fixture1:test-password-123456").TrimEnd('=');
        string example="socks://"+token+"@example.invalid:8444#test%E8%8A%82%E7%82%B9-1";
        check(example,"fixture1","test-password-123456");
        check(example.Replace("socks://",@"socks\://"),"fixture1","test-password-123456");
        string secret="???>>>:@/%23密码!";
        string padded=encode("ab:"+secret);
        Assert(padded.Contains("/")&&padded.Contains("+")&&padded.Contains("="),"exercise Base64 URI delimiters");
        check("socks5://"+padded+"@[::1]:1080","ab",secret);
        check("socks5://"+Uri.EscapeDataString(padded)+"@localhost:1080","ab",secret);
        check("SOCKS://"+padded.Replace('+','-').Replace('/','_').TrimEnd('=')+"@localhost:1080","ab",secret);
        check("socks5://test%40demo:foo%3Abar%2520@localhost:1080","test@demo","foo:bar%20");
        Assert(new Route("socks://127.0.0.1:1080#note@example.invalid").kind=="SOCKS5","no authentication with @ in label");
        Reject(()=>new Route("socks://"+encode("missing-colon")+"@localhost:1080"),"invalid encoded account");
        Reject(()=>new Route("socks5://"+encode(":password")+"@localhost:1080"),"empty encoded user");
        Reject(()=>new Route("socks5://"+encode("a:b\nc")+"@localhost:1080"),"control character");
        Reject(()=>new Route("socks://not*base64@localhost:1080"),"invalid Base64");
        Reject(()=>new Route("http://"+token+"@localhost:1080"),"HTTP syntax unchanged");
        var root=Path.GetFullPath(Path.Combine(".work","socks-import-"+Guid.NewGuid().ToString("N")));
        var w=new Workspace(root);
        Func<object,string> send=q=>w.Dispatch(js.Serialize(q));
        send(new{op="node",link=example});
        var first=w.data.nodes.Single();
        Assert(first.name=="test节点-1"&&first.address=="example.invalid:8444","single node label and endpoint");
        send(new{op="importNodes",link=encode(example+"\n"+example.Replace(":8444",":1080"))});
        Assert(w.data.nodes.Count==2,"encoded batch and duplicate");
        send(new{op="save",profile=new Profile{name="Local",engine="Chrome",requireProxy=true},link=example.Replace(":8444",":1081")});
        var saved=new Workspace(root);
        Assert(saved.data.nodes.Count==3&&saved.data.profiles.Single().proxy==saved.data.nodes.Last().id,"inline proxy saved");
        var contents=send(new{op="state"})+File.ReadAllText(Path.Combine(root,"workspace.json"));
        Assert(!contents.Contains(token)&&!contents.Contains("test-password-123456"),"no credentials in public state or plaintext workspace");
    }
    static void Regression(){
        var root=Path.GetFullPath(Path.Combine(".work","proxy-"+Guid.NewGuid().ToString("N")));
        var w=new Workspace(root);
        var js=new JavaScriptSerializer();
        Func<object,string> call=q=>w.Dispatch(js.Serialize(q));
        string link="ss://"+Convert.ToBase64String(Encoding.UTF8.GetBytes("aes-128-gcm:unitonly@127.0.0.1:9000"))+"#one";
        string text=link+"\n"+link.Split('#')[0]+"#two\nsocks5://127.0.0.1:1\nbad";
        string msg=call(new{op="importNodes",link=Convert.ToBase64String(Encoding.UTF8.GetBytes(text))});
        Assert(w.data.nodes.Count==2&&msg.Contains("行号"),"Base64, legacy SS, duplicate + malformed import");
        call(new{op="importNodes",link=link});
        Assert(w.data.nodes.Count==2,"deduplicate on reimport");
        Reject(()=>call(new{op="importNodes",link="not a link"}),"invalid batch");
        var node=w.data.nodes.Last();
        var result=js.Deserialize<ProbeResult>(call(new{op="connect",id=node.id}));
        Assert(!result.ok&&new Workspace(root).data.nodes.Last().checks.Count==1,"history persisted, upstream unavailable");
        call(new{op="node",id=node.id,name="test",link="socks5://127.0.0.1:2"});
        Assert(w.data.nodes.Last().checks.Count==0,"replacement clears stale history");
        Reject(()=>Subscription.Validate("http://proxy.example/s"),"plain HTTP subscription");
        Reject(()=>Subscription.Validate("https://127.0.0.1/a"),"loopback subscription");
        Assert(new[]{"10.0.0.2","172.16.1.1","192.168.2.1","169.254.169.254","127.0.0.1","::1","100.64.0.1"}.All(s=>!Subscription.PublicAddress(IPAddress.Parse(s))),"local addresses rejected");
        string url="https://example.org/test?token=unitonly";
        var sub=new Subscription{id=Guid.NewGuid().ToString("N"),secret=Node.Protect(url),name="fixture"};
        w.data.subscriptions.Add(sub);
        call(new{op="autoBackup",enabled=true});
        string state=call(new{op="state"});
        Assert(!state.Contains(sub.secret)&&!state.Contains("unitonly")&&!File.ReadAllText(Path.Combine(root,"workspace.json")).Contains("unitonly"),"subscription and node secrets not exposed");
        call(new{op="unsubscribe",id=sub.id});
        Assert(w.data.subscriptions.Count==0&&w.data.nodes.Count==2,"unsubscribe preserves nodes");
        Reject(()=>new Route("ss://YWVzLTEyOC1nY206dGVzdA@localhost:443?plugin=unsupported"),"unsupported SS plugin");
        Core.Validate(new Route("trojan://fixture@example.org:443?type=httpupgrade&serverName=example.org&allowInsecure=false"));
        Reject(()=>new Route("trojan://fixture@example.org:443?allowInsecure=true"),"certificate bypass rejected");
        var original=XrayManager.Verified();
        var old=js.Deserialize<XrayManager.Config>(File.ReadAllText(Path.Combine(XrayManager.Root,"current.json"))).current;
        XrayManager.Root=Path.Combine(root,"xray");
        Reject(()=>XrayManager.Verified(),"no fallback to external core");
        Func<XrayManager.Build> copy=()=>{
            var b=new XrayManager.Build{sha=old.sha,version=old.version,folder=Guid.NewGuid().ToString("N")};
            var dir=Directory.CreateDirectory(Path.Combine(XrayManager.Root,b.folder));
            File.Copy(original,Path.Combine(dir.FullName,"xray.exe"));
            return b;
        };
        var a=copy();var b2=copy();
        XrayManager.Activate(a,null);
        XrayManager.Activate(b2,a);
        XrayManager.Change(a.version,true);
        Assert(XrayManager.Verified().Contains(a.folder),"rollback verified in sandbox");
        File.AppendAllText(Path.Combine(XrayManager.Root,b2.folder,"xray.exe"),"corrupt");
        Reject(()=>XrayManager.Change(b2.version,true),"tampered rollback rejected");
        Assert(XrayManager.Verified().Contains(a.folder),"active core preserved");
        Reject(()=>XrayManager.Unpack(new XrayManager.Package{bytes=4,sha=old.sha},Path.Combine(root,"workspace.json"),"unused"),"bad package rejected");
        foreach(var b in new[]{a,b2})File.Delete(Path.Combine(XrayManager.Root,b.folder,"xray.exe"));
    }
    public static int Main(string[] args){
        try{
            if(args.Length==1&&args[0]=="socks"){Core.Inspect();SocksLinks();return 0;}
            if(args.Length==0){Console.WriteLine(XrayManager.Inspect());Regression();return 0;}
            if(args[0]=="fetch"){
                var preview=new Subscription{secret=Node.Protect("https://raw.githubusercontent.com/XTLS/Xray-core/main/README.md")};
                Assert(preview.Download().Contains("Xray"),"HTTPS download, pinned public IP and bounded text");
                return 0;
            }
            var pkg=XrayManager.Latest();
            Console.WriteLine("Official Xray "+pkg.version+" / "+pkg.sha);
            if(args[0]=="install"&&pkg.version==args[1]&&pkg.sha==args[2])XrayManager.Change(pkg.version,false);
            Console.WriteLine(XrayManager.Inspect());
            return 0;
        }catch(Exception e){Console.WriteLine(e.Message);return 1;}
    }
}
