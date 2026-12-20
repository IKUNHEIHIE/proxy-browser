using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;

class SessionLocale {
    public string lang,timezone,warning="";
}
static class LocalePolicy {
    const string Endpoint="https://ipwho.is/?fields=success,country_code,timezone.id";
    // Extra manual choices for multilingual regions never change the default country mapping.
    public static readonly string[] Languages=LocaleCatalog.Languages
        .Concat(new[]{"fr-CA","en-HK","en-IN","en-PH","es-US","zh-SG","zh-MY","fr-BE","fr-CH","it-CH","nl-BE","en-ZA"})
        .Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray();

    // Only direct and Windows-managed profiles take this path. No redirects or cookies.
    internal static string WebLookup(bool system,string endpoint){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var request=(HttpWebRequest)WebRequest.Create(endpoint);
        request.Proxy=system?WebRequest.GetSystemWebProxy():null;
        request.AllowAutoRedirect=false;
        request.KeepAlive=false;
        request.Timeout=5000;
        request.ReadWriteTimeout=3500;
        request.UserAgent="ProxyBrowser/0.21 (Windows x64)";
        using(var deadline=new Timer(_=>request.Abort(),null,6000,Timeout.Infinite))
        using(var response=(HttpWebResponse)request.GetResponse()){
            if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>8192)throw new IOException();
            using(var reader=new StreamReader(response.GetResponseStream())){
                var buffer=new char[8193];
                int count=reader.ReadBlock(buffer,0,buffer.Length);
                if(count>=buffer.Length)throw new IOException();
                return new string(buffer,0,count);
            }
        }
    }
    // Reuse the already running Xray instance, including SOCKS-side DNS. No direct fallback.
    internal static string ProxyLookup(int port,bool coordinates=false,Core core=null,ExitEndpoint probe=ExitEndpoint.None){
        if(port<1||port>65535)throw new IOException();
        var args="--disable --silent --proto =https --connect-timeout 3 --max-time 5 --max-filesize 8192 "+
            "--noproxy \"\" --proxy socks5h://127.0.0.1:"+port+
            " --write-out \"\\n%{http_code}|%{remote_ip}|%{remote_port}\" \""+(probe==ExitEndpoint.None?Url(coordinates):RoutePreview.Url(probe))+"\"";
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"curl.exe"),args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var key in new[]{"NO_PROXY","ALL_PROXY","HTTPS_PROXY","HTTP_PROXY","SSLKEYLOGFILE"})
            info.EnvironmentVariables.Remove(key);
        using(var proc=Process.Start(info)){
            if(core!=null&&core.Alive)core.Bind(proc);
            proc.BeginErrorReadLine();
            var output=proc.StandardOutput.ReadToEndAsync();
            if(!proc.WaitForExit(6000)){
                try{proc.Kill();}catch(InvalidOperationException){}
                throw new TimeoutException();
            }
            if(proc.ExitCode!=0)throw new IOException();
            var body=output.Result;
            int split=body.LastIndexOf('\n');
            if(split<=0||split>8192||body.Substring(split+1).Trim()!="200|127.0.0.1|"+port)throw new IOException();
            return body.Substring(0,split);
        }
    }
    static string Url(bool coordinates){return Endpoint+(coordinates?",latitude,longitude":"");}
    internal static string Request(Profile saved,Core core){
        saved.CheckRoute();
        if(core!=null)return ProxyLookup(core.port,saved.geo=="ip",core);
        if(!String.IsNullOrEmpty(saved.proxy)||(saved.network!="system"&&saved.network!="direct"))throw new IOException();
        return WebLookup(saved.network=="system",Url(saved.geo=="ip"));
    }
    static string Field(Dictionary<string,object> result,string key){
        object value;
        return result!=null&&result.TryGetValue(key,out value)?value as string:null;
    }

    // Never persist the server response, IP or automatically chosen locale.
    internal static Profile Resolve(Profile saved,Func<string> lookup,out SessionLocale session){
        session=null;
        if(!saved.ipLang&&!saved.ipZone&&saved.geo!="ip")return saved;
        var launch=saved.LaunchCopy();
        launch.ipLang=launch.ipZone=false;
        bool langOk=!saved.ipLang,zoneOk=!saved.ipZone;
        try{
            var json=new JavaScriptSerializer{MaxJsonLength=8192,RecursionLimit=6};
            var data=json.Deserialize<Dictionary<string,object>>(lookup());
            object ok,zone;
            if(data!=null&&data.TryGetValue("success",out ok)&&true.Equals(ok)){
                if(saved.geo=="ip")LocationPolicy.FromIP(launch,data);
                var country=Field(data,"country_code");
                if(saved.ipLang&&country!=null&&country.Length==2){
                    string lang=LocaleCatalog.Languages.FirstOrDefault(l=>l.EndsWith("-"+country,StringComparison.Ordinal));
                    if(lang!=null){launch.lang=lang;langOk=true;}
                }
                if(saved.ipZone&&data.TryGetValue("timezone",out zone)){
                    string id=Field(zone as Dictionary<string,object>,"id");
                    if(!String.IsNullOrEmpty(id)&&LocaleCatalog.Zones.Contains(id)){
                        launch.timezone=id;zoneOk=true;
                    }
                }
            }
        }catch(Exception){
            // Do not expose network details, addresses or provider responses in the workbench.
        }
        // Omitting a language on failure can reactivate a previous session's stored preference.
        if(!langOk&&String.IsNullOrEmpty(launch.lang)){
            var choices=new[]{CultureInfo.CurrentUICulture.Name,CultureInfo.CurrentCulture.Name};
            launch.lang=choices.FirstOrDefault(c=>Languages.Contains(c))
                ?? Languages.FirstOrDefault(c=>c.StartsWith(choices[0].Split('-')[0]+"-",StringComparison.OrdinalIgnoreCase))
                ?? "en-US";
        }
        session=new SessionLocale{lang=launch.lang,timezone=launch.timezone};
        if(!langOk||!zoneOk){
            var fields=new List<string>();
            if(!langOk)fields.Add("语言 "+launch.lang);
            if(!zoneOk)fields.Add("时区 "+(launch.timezone==""?"跟随系统":launch.timezone));
            session.warning=(!langOk&&!zoneOk?"语言和时区":langOk?"时区":"语言")+"定位失败，本次采用"+String.Join("、",fields);
        }
        if(launch.geo=="ip"){
            launch.geo="block";launch.geoAllow=false;
            if(session.warning!="")session.warning+="。";
            session.warning+="未取得出口坐标，本次已禁止网页定位";
        }
        return launch;
    }
}
