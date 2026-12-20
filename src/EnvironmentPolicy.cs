using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

static class EnvironmentPolicy {
    // Exact matches only. Never append an arbitrary command line from a profile or import.
    public static readonly string[] Switches={
        "--disable-notifications","--disable-extensions","--disable-print-preview",
        "--disable-smooth-scrolling","--disable-pinch","--disable-translate",
        "--blink-settings=imagesEnabled=false","--autoplay-policy=user-gesture-required"
    };
    public static string Arguments(Profile p){
        if(p.launchOptions==null||p.launchOptions.Length>1024)throw new Exception("启动参数无效。");
        var args=p.launchOptions.Split('\n').Select(s=>s.Trim()).Where(s=>s!="").ToArray();
        if(args.Any(arg=>!Switches.Contains(arg))||args.Length!=args.Distinct().Count())
            throw new Exception("启动参数超出允许范围或重复，请从列表选择。");
        if(p.preferGPU&&(p.noGPU||p.warp||p.strictGL))throw new Exception("优先硬件加速与软件渲染或禁用 GPU 冲突。");
        return (p.preferGPU?" --enable-gpu-rasterization":"")+String.Concat(args.Select(arg=>" "+arg));
    }
    public static int[] Ports(Profile p){
        if(p.portAllow==null||p.portAllow.Length>192||(!p.portGuard&&p.portAllow!=""))
            throw new Exception("仅开启本地端口保护时可设置例外。");
        if(p.portAllow=="")return new int[0];
        var parts=p.portAllow.Split(',', '，').Select(x=>x.Trim()).ToArray();
        if(parts.Length>32||parts.Any(x=>!Regex.IsMatch(x,@"\A[1-9][0-9]{0,4}\z")||Int32.Parse(x)>65535)
            ||parts.Distinct().Count()!=parts.Length)throw new Exception("请输入最多 32 个不重复的端口（1–65535），用逗号分隔。");
        return parts.Select(Int32.Parse).ToArray();
    }
    public static void Check(Profile p){
        Arguments(p);Ports(p);
        if(!new[]{"","on","off"}.Contains(p.dnt))throw new Exception("请重新选择 Do Not Track。");
        if(p.localName==null||p.localMac==null||
           (p.localName!=""&&!Regex.IsMatch(p.localName,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,30}\z"))||
           (p.localMac!=""&&!Regex.IsMatch(p.localMac,@"\A[0-9a-fA-F]{2}(?:-[0-9a-fA-F]{2}){5}\z"))||
           (!Engines.IsFingerprint(p.engine)&&(p.localName!=""||p.localMac!="")))
            throw new Exception("请检查本地模拟名称、MAC 格式与内核。");
    }
    // Browser network URL patterns run in order. Allow only the configured destination
    // ports, including canonical empty port for default HTTP/HTTPS. Never bypass permissions.
    public static object Rules(Profile p){
        if(!p.portGuard)return null;
        var rules=new List<object>();
        foreach(int port in Ports(p)){
            rules.Add(new{urlPattern="*://*:"+port+"/*",block=false});
            if(port==80||port==443)
                foreach(var scheme in port==80?new[]{"http","ws"}:new[]{"https","wss"})
                    rules.Add(new{urlPattern=scheme+"://*:/*",block=false});
        }
        var hosts=new[]{"localhost","localhost.","*.localhost","*.localhost.","0.0.0.0","127.*","10.*","192.168.*",
            "169.254.*","[::]","[::1]","[::ffff:*]","[fc*]","[fd*]","[fe8*]","[fe9*]","[fea*]","[feb*]"}
            .Concat(Enumerable.Range(16,16).Select(n=>"172."+n+".*"));
        var urls=hosts.SelectMany(h=>new[]{"*://"+h+":*/*","*://"+h+"/*"}).ToArray();
        return new{urlPatterns=rules,urls};
    }

    // Preserve unrelated Chromium JSON verbatim, including large numbers and escaped strings.
    // The marker contains only the pre-override DNT state, never the complete preferences.
    public static void Tracking(string dir,string mode){
        var marker=Path.Combine(dir,"proxy-browser-dnt.original");
        if(mode==""&&!File.Exists(marker))return;
        string folder=Path.Combine(dir,"Default"),file=Path.Combine(folder,"Preferences");
        Directory.CreateDirectory(folder);
        try{
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            var json=new JavaScriptSerializer{MaxJsonLength=16777216};
            string raw=File.Exists(file)?File.ReadAllText(file,new UTF8Encoding(false,true)):"{}";
            const string key="enable_do_not_track";
            var obj=json.Deserialize<Dictionary<string,object>>(raw);
            bool present=obj.ContainsKey(key);
            var matches=Regex.Matches(raw,"\"enable_do_not_track\"\\s*:\\s*(true|false)");
            if(matches.Count!=(present?1:0)||(present&&!(obj[key] is bool)))throw new InvalidDataException();
            if(!File.Exists(marker))Workspace.WriteAtomic(marker,present?((bool)obj[key]?"on":"off"):"unset",null);
            var target=mode==""?File.ReadAllText(marker):mode;
            if(!new[]{"on","off","unset"}.Contains(target))throw new InvalidDataException();
            string value=target=="on"?"true":"false",updated=raw;
            if(present){
                var match=matches[0];
                if(target=="unset"){
                    int a=match.Index,b=a+match.Length;
                    while(b<raw.Length&&Char.IsWhiteSpace(raw[b]))b++;
                    if(raw[b]==',')b++;
                    else{while(a>0&&Char.IsWhiteSpace(raw[a-1]))a--;if(a>0&&raw[a-1]==',')a--;}
                    updated=raw.Remove(a,b-a);
                }else{
                    var part=match.Groups[1];
                    updated=raw.Remove(part.Index,part.Length).Insert(part.Index,value);
                }
            }else if(target!="unset")updated=raw.Insert(raw.IndexOf('{')+1,"\""+key+"\":"+value+(obj.Count==0?"":","));
            if(updated!=raw){
                var result=json.Deserialize<Dictionary<string,object>>(updated);
                if(target=="unset"?result.ContainsKey(key):!Object.Equals(result[key],target=="on"))throw new InvalidDataException();
                Workspace.WriteAtomic(file,updated,null);
            }
            if(mode=="")File.Delete(marker);
        }catch{throw new Exception("无法安全更新当前环境的 Do Not Track 偏好，已取消启动。");}
    }
}
