using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

// Google Stable or one explicitly pinned third-party release.
// A saved profile stores an exact version key, never a path or a remote URL.
static class Engines {
    public const string FpVersion="157.0.8103.78", FpKey="CMX "+FpVersion;
    public const string LegacyVersion="150.0.7871.186", LegacyKey="FPC "+LegacyVersion;
    const string FpUrl="https://github.com/xiaozhou26/Chromix/releases/download/v"+FpVersion+"/chromix-win-x64.zip";
    const string PackageHash="BA5BE91A09DF9648F665AE9A6B680B512568543B3E46518AFF46E0B5CAB98557";
    static string FpDir{get{return Path.Combine(Root,"chromix-"+FpVersion);}}
    static string LegacyDir{get{return Path.Combine(Root,"fpc-"+LegacyVersion);}}
    public static bool IsFingerprint(string key){return key==FpKey||key==LegacyKey;}
    static void Verify(string file,string expected){
        using(var hash=SHA256.Create())
        using(var input=File.OpenRead(file))
            if(BitConverter.ToString(hash.ComputeHash(input)).Replace("-","")!=expected)
                throw new Exception("指纹内核 SHA-256 校验失败，已停止。请检查安装来源与文件完整性。");
    }
    internal static void VerifyPackage(string file){Verify(file,PackageHash);}
    public static void VerifyFingerprintEngine(string key){
        if(key==LegacyKey){
            Verify(Path.Combine(LegacyDir,"chrome.exe"),"65D0807599B5430FFBD9DFFB60CD020464815F10557352959E3AA4C125A5C439");
            Verify(Path.Combine(LegacyDir,"chrome.dll"),"6464A50A8F8EAE824F85733B52BC42912405390AC7DCB2A7FDA7228EA51CBBAC");
        }else if(key==FpKey){
            VerifyChromix(FpDir);
        }else throw new ArgumentException("Unknown engine");
    }
    static void VerifyChromix(string dir){
        Verify(Path.Combine(dir,"chrome.exe"),"773B766F4FFCC388EDD34E3D0374BBF5FD090172958757AAAC2B4D0671BEE969");
        Verify(Path.Combine(dir,"chrome.dll"),"415574BC17C6F546D8BC0EB4886FA216EC84BC996B45461B7890F17DE8593CBE");
    }
    internal static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IsletBrowser","engines");
    const string Catalog="https://googlechromelabs.github.io/chrome-for-testing/last-known-good-versions-with-downloads.json";
    static readonly Regex Number=new Regex(@"\A[1-9]\d{1,3}\.\d{1,5}\.\d{1,6}\.\d{1,5}\z",RegexOptions.CultureInvariant);
    static int installing;
    public static volatile string Progress="";
    public class Choice {public string key,version,title; public bool pinned;}
    class Manifest { public Dictionary<string,Release> channels; }
    class Release { public string version;public Dictionary<string,Asset[]> downloads; }
    class Asset { public string platform,url; }
    static string Url(string version){return "https://storage.googleapis.com/chrome-for-testing-public/"+version+"/win64/chrome-win64.zip";}
    static string VersionOf(string path){
        var v=FileVersionInfo.GetVersionInfo(path);
        return String.Join(".",v.FileMajorPart,v.FileMinorPart,v.FileBuildPart,v.FilePrivatePart);
    }
    static bool Valid(string dir,string v){
        string exe=Path.Combine(dir,"chrome.exe"),dll=Path.Combine(dir,"chrome.dll");
        return File.Exists(exe)&&File.Exists(dll)&&VersionOf(exe)==v&&VersionOf(dll)==v;
    }
    public static string PathFor(string key){
        if(key==FpKey && Valid(FpDir,FpVersion))return Path.Combine(FpDir,"chrome.exe");
        if(key==LegacyKey && Valid(LegacyDir,LegacyVersion))return Path.Combine(LegacyDir,"chrome.exe");
        string path;
        if(key!=null&&Browser.Paths.TryGetValue(key,out path)&&File.Exists(path))return path;
        if(key!=null&&key.StartsWith("CFT ",StringComparison.Ordinal)&&Number.IsMatch(key.Substring(4))){
            var v=key.Substring(4);
            var dir=Path.Combine(Root,v);
            if(Valid(dir,v))return Path.Combine(dir,"chrome.exe");
        }
        throw new Exception("所选浏览器版本不可用。请恢复对应内核，或复制为新环境并选择其他浏览器。");
    }
    public static List<Choice> List(){
        var list=new List<Choice>();
        foreach(var kv in Browser.Paths)
            if(File.Exists(kv.Value))list.Add(new Choice{key=kv.Key,title=kv.Key,version=VersionOf(kv.Value)});
        if(Directory.Exists(Root)){
            foreach(var v in Directory.GetDirectories(Root).Select(Path.GetFileName).Where(x=>Number.IsMatch(x)).OrderByDescending(x=>new Version(x))){
                if(Valid(Path.Combine(Root,v),v))list.Add(new Choice{key="CFT "+v,title="Chrome for Testing",version=v,pinned=true});
            }
        }
        if(Valid(FpDir,FpVersion))list.Add(new Choice{key=FpKey,title="Chromix",version=FpVersion,pinned=true});
        if(Valid(LegacyDir,LegacyVersion))list.Add(new Choice{key=LegacyKey,title="Fingerprint Chromium · 兼容",version=LegacyVersion,pinned=true});
        return list;
    }
    static HttpWebResponse Open(string url){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.AllowAutoRedirect=false;
        request.Timeout=20000;request.ReadWriteTimeout=45000;
        request.UserAgent="ProxyBrowser/0.17 (Windows x64)";
        var response=(HttpWebResponse)request.GetResponse();
        if(url==FpUrl && (int)response.StatusCode==302){
            string location=response.Headers["Location"];
            response.Dispose();
            Uri next;
            if(!Uri.TryCreate(location,UriKind.Absolute,out next)||next.Scheme!="https"||!next.IsDefaultPort||
               next.Host!="release-assets.githubusercontent.com"||next.UserInfo!="")throw new Exception("指纹内核下载地址异常。");
            return Open(next.AbsoluteUri);
        }
        if(response.StatusCode!=HttpStatusCode.OK){response.Dispose();throw new Exception("官方源没有返回完整安装包。");}
        return response;
    }
    public static string Stable(){
        try{
            using(var r=Open(Catalog))
            using(var reader=new StreamReader(r.GetResponseStream())){
                var buffer=new char[262144];
                int n=reader.ReadBlock(buffer,0,buffer.Length);
                if(n==buffer.Length)throw new InvalidDataException();
                var stable=new JavaScriptSerializer().Deserialize<Manifest>(new string(buffer,0,n)).channels["Stable"];
                if(!Number.IsMatch(stable.version)||!stable.downloads["chrome"].Any(a=>a.platform=="win64"&&a.url==Url(stable.version)))
                    throw new InvalidDataException();
                return stable.version;
            }
        }catch(Exception e){throw new Exception("未能读取 Google 官方稳定版清单，请检查网络后重试。已安装的版本仍可使用。",e);}
    }
    internal static void Extract(string file,string dir,bool fingerprint=false){
        string prefix=Path.GetFullPath(dir)+Path.DirectorySeparatorChar;
        long total=0;
        using(var z=ZipFile.OpenRead(file)){
            foreach(var item in z.Entries){
                string top=fingerprint?"chromix/":"chrome-win64/";
                // The upstream Windows ZIP uses backslashes. Normalize before checking every component.
                string name=item.FullName.Replace('\\','/');
                if(!name.StartsWith(top,StringComparison.Ordinal)||name.Contains(":")||name.Contains("//")||
                   name.Split('/').Any(part=>part.EndsWith(".")||part.EndsWith(" ")))throw new InvalidDataException();
                if(name.EndsWith("/"))continue;
                string dest=Path.GetFullPath(Path.Combine(dir,name.Substring(top.Length)));
                total=checked(total+item.Length);
                if(!dest.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||total>1600000000)throw new InvalidDataException();
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                item.ExtractToFile(dest);
            }
        }
    }
    static void AllowSandboxRead(string dir){
        // Browser application files only. No write access, no profile directories.
        var folder=new DirectoryInfo(dir);
        if((folder.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException();
        var acl=folder.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier("S-1-15-2-1"),FileSystemRights.ReadAndExecute,
            InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        folder.SetAccessControl(acl);
    }
    const string Upstream="https://api.github.com/repos/xiaozhou26/Chromix/releases/latest";
    internal static string ParseRelease(string raw){
        var meta=new JavaScriptSerializer{MaxJsonLength=262144}.Deserialize<Dictionary<string,object>>(raw);
        object tag;
        if(meta==null||!meta.TryGetValue("tag_name",out tag)||!(tag is string))throw new InvalidDataException();
        string value=(string)tag;
        if(!value.StartsWith("v",StringComparison.Ordinal)||!Number.IsMatch(value.Substring(1)))throw new InvalidDataException();
        return value.Substring(1);
    }
    public static object CheckRelease(){
        try{
            using(var r=Open(Upstream))
            using(var reader=new StreamReader(r.GetResponseStream())){
                var buf=new char[262144];int n=reader.ReadBlock(buf,0,buf.Length);
                if(n==buf.Length)throw new InvalidDataException();
                var latest=ParseRelease(new string(buf,0,n));
                return new{latest,approved=FpVersion,newer=new Version(latest)>new Version(FpVersion)};
            }
        }catch{throw new Exception("无法读取 Chromix 的 GitHub 发布信息，请稍后重试。未更改本地内核。");}
    }
    internal static void SwapVerified(string unpack,string dest,Action verify){
        string prior=dest+".previous-"+Guid.NewGuid().ToString("N");
        bool replacing=Directory.Exists(dest);
        if(replacing){
            if((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            Directory.Move(dest,prior);
        }
        try{
            Directory.Move(unpack,dest);
            try{verify();}
            catch{Directory.Move(dest,unpack);throw;}
        }catch{
            if(replacing&&!Directory.Exists(dest))Directory.Move(prior,dest);
            throw;
        }
    }
    public static void Install(string v,bool repair=false){
        bool fp=v==FpKey;
        if(Interlocked.CompareExchange(ref installing,1,0)!=0)throw new Exception("已有下载任务，请稍候。");
        string tmp=null;
        try{
            Progress=fp?"正在连接 GitHub":"正在核对官方清单";
            if(!Environment.Is64BitOperatingSystem)throw new Exception("独立浏览器需要 64 位 Windows。");
            if(!fp&&(v==null||!Number.IsMatch(v)||Stable()!=v))throw new Exception("稳定版清单已更新，请重新检查版本。");
            var dest=fp?FpDir:Path.Combine(Root,v);
            var version=fp?FpVersion:v;
            if(!(repair&&fp)&&Valid(dest,version)){if(fp)VerifyFingerprintEngine(FpKey);AllowSandboxRead(dest);return;}
            if(!(repair&&fp)&&Directory.Exists(dest))throw new Exception("存在不完整的同版本目录，请检查本机内核目录。");
            Directory.CreateDirectory(Root);
            tmp=Path.Combine(Root,"pending-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            var file=Path.Combine(tmp,"package.zip");
            var unpack=Path.Combine(tmp,"browser");
            using(var r=Open(fp?FpUrl:Url(v)))
            using(var src=r.GetResponseStream())
            using(var output=File.Create(file)){
                long expected=r.ContentLength,received=0;
                if(expected>500000000)throw new InvalidDataException();
                int n;byte[] buffer=new byte[131072];
                while((n=src.Read(buffer,0,buffer.Length))>0){
                    received+=n;
                    if(received>500000000)throw new InvalidDataException();
                    output.Write(buffer,0,n);
                    Progress="已下载 "+received/1048576+" MB"+(expected>0?" / "+expected/1048576+" MB":"");
                }
                if(expected>0&&received!=expected)throw new InvalidDataException();
            }
            Progress="正在校验安装包并解压";
            if(fp)VerifyPackage(file);
            Extract(file,unpack,fp);
            if(!Valid(unpack,version))throw new Exception("浏览器程序与清单版本不一致，未安装。");
            if(fp)VerifyChromix(unpack);
            AllowSandboxRead(unpack);
            if(fp)SwapVerified(unpack,dest,()=>{PathFor(FpKey);VerifyFingerprintEngine(FpKey);});
            else Directory.Move(unpack,dest);
        }catch(WebException){throw new Exception("浏览器下载中断，请检查 "+(fp?"GitHub":"Google")+" 下载源的连接后重试。");}
        catch(IOException){throw new Exception("无法写入内核文件，请检查磁盘空间与文件权限。");}
        finally{
            if(tmp!=null&&Directory.Exists(tmp))try{Directory.Delete(tmp,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            Progress="";Interlocked.Exchange(ref installing,0);
        }
    }
}
