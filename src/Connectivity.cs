using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

// A real, certificate-checked HTTPS request, not just the local SOCKS greeting.
// Only these two endpoints can be reached by this operation.
class ProbeResult {
    public bool ok;
    public int ms, status;
    public string target="",detail="",checkedAt="";
}
static class Connectivity {
    static readonly SemaphoreSlim Slots=new SemaphoreSlim(2,2);
    public static bool Active{get{return Slots.CurrentCount<2;}}
    static string Explain(int code){
        switch(code){
            case 5:case 7:return "无法连接本地 Xray 入口";
            case 28:return "请求超时";
            case 35:return "TLS 握手未完成";
            case 60:case 77:return "证书验证失败";
            case 52:case 55:case 56:return "连接中断或无响应";
            case 97:return "SOCKS5 连接被拒绝";
            default:return "请求失败（curl "+code+"）";
        }
    }
    static ProbeResult Request(Core core,string target){
        int port=core.port;
        var res=new ProbeResult{target=target};
        var binary=Path.Combine(Environment.SystemDirectory,"curl.exe");
        var args="--disable --silent --output NUL --noproxy \"\" --proxy socks5h://127.0.0.1:"+port+
            " --connect-timeout 7 --max-time 10 --max-filesize 65536 --proto =https"+
            " --write-out \"%{http_code}|%{time_total}|%{remote_ip}|%{remote_port}\" https://"+target+"/generate_204";
        var info=new ProcessStartInfo(binary,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var name in new[]{"NO_PROXY","ALL_PROXY","HTTPS_PROXY","HTTP_PROXY","SSLKEYLOGFILE"})info.EnvironmentVariables.Remove(name);
        using(var proc=Process.Start(info)){
            if(core!=null&&core.Alive)core.Bind(proc);
            proc.BeginErrorReadLine();
            var output=proc.StandardOutput.ReadToEndAsync();
            if(!proc.WaitForExit(12500)){
                try{proc.Kill();}catch(InvalidOperationException){}
                res.detail="测试超时";return res;
            }
            if(proc.ExitCode!=0){res.detail=Explain(proc.ExitCode);return res;}
            string[] values=output.Result.Trim().Split('|');
            double seconds;
            if(values.Length!=4||values[2]!="127.0.0.1"||values[3]!=port.ToString(CultureInfo.InvariantCulture)||
                !Int32.TryParse(values[0],out res.status)||!Double.TryParse(values[1],NumberStyles.Float,CultureInfo.InvariantCulture,out seconds)){
                res.detail="无法确认请求是否通过指定入口";return res;
            }
            res.ms=(int)Math.Max(1,Math.Round(seconds*1000));
            res.ok=res.status==204;
            res.detail=res.ok?"HTTPS 204":"预期 204，收到 HTTP "+res.status;
            return res;
        }
    }
    // The startup check must use the very same core and port as the upcoming browser.
    internal static ProbeResult CheckRoute(Core core){
        var res=Request(core,"cp.cloudflare.com");
        if(!res.ok && core.Alive){
            var second=Request(core,"www.gstatic.com");
            if(!second.ok)second.detail="Cloudflare · "+res.detail+" / Google · "+second.detail;
            res=second;
        }
        if(!core.Alive){res.ok=false;res.detail="Xray 意外退出";}
        res.checkedAt=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        return res;
    }
    public static ProbeResult Check(Node node){
        if(!Slots.Wait(0))throw new Exception("已有两项测试正在运行，请稍后重试。");
        string stage="节点配置无法读取，请重新保存节点";
        try{
            if(!File.Exists(Path.Combine(Environment.SystemDirectory,"curl.exe")))throw new FileNotFoundException();
            var route=new Route(node.Link());
            stage="Xray 校验或本地入口启动失败";
            Core.Validate(route);
            using(var core=new Core(route)){
                stage="无法执行 HTTPS 测试";
                return CheckRoute(core);
            }
        }catch(FileNotFoundException){return new ProbeResult{detail="缺少 Windows 系统 curl.exe",checkedAt=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")};}
        catch(Exception){return new ProbeResult{detail=stage,checkedAt=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")};}
        finally{Slots.Release();}
    }
}
