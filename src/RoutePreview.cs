using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

// A user-initiated check of the requested route, separate from browser measurements.
// Only fixed HTTPS destinations. Never fall back to another route or update exit history.
enum ExitEndpoint { None, Region, IPv6 }
static class RoutePreview {
    static readonly SemaphoreSlim slots=new SemaphoreSlim(2,2);
    internal static string Url(ExitEndpoint endpoint){
        if(endpoint==ExitEndpoint.Region)return "https://ipwho.is/?fields=success,ip,country_code,timezone.id";
        if(endpoint==ExitEndpoint.IPv6)return "https://api6.ipify.org";
        throw new ArgumentException();
    }
    internal static object Measure(string link,bool system){
        if(!slots.Wait(0))throw new Exception("已有检测正在进行，请稍后再试。");
        try{
            using(var core=link==null?null:new Core(new Route(link))){
                return Read(endpoint=>core==null?LocalePolicy.WebLookup(system,Url(endpoint)):
                    LocalePolicy.ProxyLookup(core.port,false,core,endpoint));
            }
        }catch{throw new Exception("所选线路出口检测失败或超时，请检查网络与节点配置。");}
        finally{slots.Release();}
    }
    internal static object Read(Func<ExitEndpoint,string> lookup){
        var watch=Stopwatch.StartNew();
        var result=new JavaScriptSerializer{MaxJsonLength=8192,RecursionLimit=6}
            .Deserialize<Dictionary<string,object>>(lookup(ExitEndpoint.Region));
        var ms=watch.ElapsedMilliseconds;
        object ok,raw;
        if(result==null||!result.TryGetValue("success",out ok)||!true.Equals(ok)||
            !result.TryGetValue("ip",out raw))throw new InvalidDataException();
        string ip=NetworkReading.Address(raw as string,0);
        if(ip=="")throw new InvalidDataException();
        string country="",zone="",ipv6=ip.Contains(":")?ip:"";
        if(result.TryGetValue("country_code",out raw)&&raw is string&&((string)raw).Length==2)country=(string)raw;
        if(result.TryGetValue("timezone",out raw)){
            var tz=raw as Dictionary<string,object>;
            if(tz!=null&&tz.TryGetValue("id",out raw)&&raw is string&&((string)raw).Length<=64)zone=(string)raw;
        }
        if(ipv6=="")try{ipv6=NetworkReading.Address(lookup(ExitEndpoint.IPv6).Trim(),6);}catch{}
        return new{ip,country,zone,ipv6,ms,time=DateTime.Now.ToString("HH:mm:ss")};
    }
}
