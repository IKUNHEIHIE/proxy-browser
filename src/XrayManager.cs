using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

static class XrayManager {
    const string Api="https://api.github.com/repos/XTLS/Xray-core/releases/latest";
    const string ZipName="Xray-windows-64.zip";
    const int Limit=96*1024*1024;
    internal static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IsletBrowser","xray");
    static readonly Regex Tag=new Regex(@"\A\d{1,4}\.\d{1,3}\.\d{1,3}\z");
    static readonly Regex Digest=new Regex(@"\A[0-9a-f]{64}\z");
    static string State{get{return Path.Combine(Root,"current.json");}}
    static string Url(string v){return "https://github.com/XTLS/Xray-core/releases/download/v"+v+"/"+ZipName;}
    public class Package {public string version,sha;public long bytes;}
    class Asset {public string name,digest,browser_download_url;public long size;}
    class Release {public string tag_name;public Asset[] assets;public bool draft,prerelease;}
    internal class Build {public string version,folder,sha;}
    internal class Config {public Build current,previous;}
    static int changing;
    public static bool Active{get{return Interlocked.CompareExchange(ref changing,0,0)!=0;}}
    public static volatile string Progress="";
    static Config Read(){
        if(!File.Exists(State))return new Config();
        try{return new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(State))??new Config();}
        catch{return new Config();}
    }
    static string FileOf(Build b){
        if(b==null||!Tag.IsMatch(b.version??"")||!Digest.IsMatch(b.sha??"")||
           !Regex.IsMatch(b.folder??"",@"\A[0-9a-f]{32}\z"))return null;
        return Path.Combine(Root,b.folder,"xray.exe");
    }
    public static string Current{get{return FileOf(Read().current);}}
    public static string Previous{get{var b=Read().previous;return File.Exists(FileOf(b))?b.version:"";}}
    static string Hash(string file){
        using(var h=SHA256.Create())using(var s=File.OpenRead(file))
            return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();
    }
    static string Check(Build b){
        string file=FileOf(b);
        if(!File.Exists(file))throw new Exception("请在「版本与数据 → Xray-core」安装或修复独立内核。");
        if(Hash(file)!=b.sha)throw new Exception("Xray-core 文件校验失败，请重新安装。");
        return file;
    }
    public static string Verified(){return Check(Read().current);}
    static void Test(Build b){
        var file=Check(b);
        using(var proc=Process.Start(new ProcessStartInfo(file,"version"){WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
            if(!proc.WaitForExit(6000)){proc.Kill();throw new Exception("Xray-core 版本检查超时。");}
            if(proc.ExitCode!=0||!(proc.StandardOutput.ReadLine()??"").StartsWith("Xray "+b.version+" ",StringComparison.Ordinal))
                throw new Exception("Xray-core 版本不符，未启用。");
        }
    }
    public static string Inspect(){
        var b=Read().current;
        if(b==null)return "未安装 Xray-core";
        Test(b);return "Xray "+b.version;
    }
    static HttpWebResponse Fetch(string url,bool follow){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.AllowAutoRedirect=false;req.Timeout=20000;req.ReadWriteTimeout=45000;
        req.UserAgent="ProxyBrowser-Xray-Manager/0.21";
        var res=(HttpWebResponse)req.GetResponse();
        if(follow&&(int)res.StatusCode==302){
            string location=res.Headers["Location"];res.Dispose();
            Uri next;
            if(!Uri.TryCreate(location,UriKind.Absolute,out next)||next.Scheme!="https"||!next.IsDefaultPort||
               next.Host!="release-assets.githubusercontent.com"||next.UserInfo!="")throw new InvalidDataException();
            return Fetch(next.AbsoluteUri,false);
        }
        if(res.StatusCode!=HttpStatusCode.OK){res.Dispose();throw new InvalidDataException();}
        return res;
    }
    internal static Package Parse(string text){
        var r=new JavaScriptSerializer().Deserialize<Release>(text);
        if(r==null||r.draft||r.prerelease||r.tag_name==null||!r.tag_name.StartsWith("v")||
           !Tag.IsMatch(r.tag_name.Substring(1))||r.assets==null)throw new InvalidDataException();
        string version=r.tag_name.Substring(1);
        var a=r.assets.Single(x=>x.name==ZipName);
        if(a.browser_download_url!=Url(version)||a.size<1||a.size>Limit||a.digest==null||
           !a.digest.StartsWith("sha256:")||!Digest.IsMatch(a.digest.Substring(7)))throw new InvalidDataException();
        return new Package{version=version,sha=a.digest.Substring(7),bytes=a.size};
    }
    public static Package Latest(){
        try{
            using(var r=Fetch(Api,false))using(var reader=new StreamReader(r.GetResponseStream())){
                var buf=new char[1048576];int n=reader.ReadBlock(buf,0,buf.Length);
                if(n==buf.Length)throw new InvalidDataException();
                return Parse(new string(buf,0,n));
            }
        }catch{throw new Exception("无法核实 GitHub 官方稳定版及 SHA-256，请检查网络或稍后再试。");}
    }
    internal static void Activate(Build next,Build previous){
        Test(next);
        Workspace.WriteAtomic(State,new JavaScriptSerializer().Serialize(new Config{current=next,previous=previous}),null);
    }
    internal static void Unpack(Package pkg,string zip,string dest){
        if(new FileInfo(zip).Length!=pkg.bytes||Hash(zip)!=pkg.sha)throw new Exception("安装包长度或 SHA-256 不匹配，已取消。");
        using(var archive=ZipFile.OpenRead(zip)){
            var item=archive.Entries.Single(e=>e.FullName=="xray.exe");
            if(item.Length<1||item.Length>Limit)throw new InvalidDataException();
            item.ExtractToFile(dest);
        }
    }
    public static void Change(string requested,bool rollback){
        if(Interlocked.CompareExchange(ref changing,1,0)!=0)throw new Exception("Xray-core 正在维护中。");
        string zip=null;
        try{
            var current=Read();
            if(rollback){
                if(current.previous==null||current.previous.version!=requested)throw new Exception("回退版本已变化，请刷新。");
                Activate(current.previous,current.current);
            }else{
                if(!Environment.Is64BitOperatingSystem)throw new Exception("需要 Windows x64。");
                Progress="正在核实官方发布";
                var pkg=Latest();
                if(requested!=pkg.version)throw new Exception("官方版本已变化，请重新检查。");
                var build=new Build{version=pkg.version,folder=Guid.NewGuid().ToString("N")};
                string dir=Path.Combine(Root,build.folder);
                Directory.CreateDirectory(dir);
                zip=Path.Combine(dir,"download.tmp");
                using(var res=Fetch(Url(pkg.version),true))using(var stream=res.GetResponseStream())using(var dst=File.Create(zip)){
                    var buf=new byte[131072];int count;
                    while((count=stream.Read(buf,0,buf.Length))>0){
                        if(dst.Position+count>pkg.bytes)throw new InvalidDataException();
                        dst.Write(buf,0,count);
                        Progress="下载 Xray-core · "+(100*dst.Position/pkg.bytes)+"%";
                    }
                }
                Progress="校验安装包及版本";
                string file=Path.Combine(dir,"xray.exe");
                Unpack(pkg,zip,file);
                build.sha=Hash(file);
                var previous=current.previous;
                try{if(current.current!=null&&current.current.version!=build.version){Check(current.current);previous=current.current;}}catch{}
                Activate(build,previous);
            }
            Core.Inspect();
        }catch(WebException){throw new Exception("Xray-core 官方下载失败，当前版本未切换。");}
        finally{try{if(zip!=null&&File.Exists(zip))File.Delete(zip);}catch{}Progress="";Interlocked.Exchange(ref changing,0);}
    }
}
