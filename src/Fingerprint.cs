using System;
using System.Collections.Generic;
using System.Linq;

// The workspace owns the seed. Clients can request a replacement, never supply it.
static class Fingerprint {
    public const int TaskbarHeight=48;
    public static readonly int[] Threads={4,6,8,12,16,24,32};
    public static readonly string[] Screens={"1280x720","1366x768","1440x900","1536x864","1600x900","1920x1080","1920x1200","2560x1440"};
    public static readonly string[] MemorySizes={"4","8","16","32"};
    const string BaseFonts="Arial,Segoe UI,Microsoft YaHei,Consolas,Times New Roman,SimSun,SimHei,Segoe UI Emoji";
    public static readonly string[] Zones=LocaleCatalog.Zones;

    public static void Assign(Profile p,Profile old,Data d,bool rotate){
        if(!Engines.IsFingerprint(p.engine)){
            if(rotate||p.seed!=0)throw new Exception("请选择指纹内核后再生成设备指纹。");
            return;
        }
        if(old!=null&&!rotate){p.seed=old.seed;return;}
        do{p.seed=BitConverter.ToInt32(Guid.NewGuid().ToByteArray(),0)&Int32.MaxValue;}
        while(p.seed==0||d.profiles.Any(x=>x.seed==p.seed));
    }
    public static int Count(Profile p){
        if(p.cpu=="native")return Environment.ProcessorCount;
        return p.cpu==""?Threads[p.seed%Threads.Length]:Threads.First(n=>n.ToString()==p.cpu);
    }
    public static string Screen(Profile p){
        return p.screen==""?Screens[(p.seed/Threads.Length)%Screens.Length]:p.screen;
    }
    public static string Memory(Profile p){
        if(p.ram!="")return p.ram;
        int cpu=Count(p);
        int tier=cpu<=6?0:cpu<=12?1:2;
        return MemorySizes[tier+(p.seed/Threads.Length/Screens.Length)%2];
    }
    public static string Inspection(Profile p){
        if(!Engines.IsFingerprint(p.engine))return "";
        Check(p);
        var spec="&cpu="+(p.cpu=="native"?"native":Count(p).ToString())+"&tz="+Uri.EscapeDataString(p.timezone);
        if(p.engine==Engines.FpKey)spec+="&screen="+Screen(p)+"&ram="+Memory(p);
        return spec;
    }
    public static void Check(Profile p){
        if(p.engine==Engines.FpKey){
            if((p.screen!=""&&!Screens.Contains(p.screen))||(p.ram!=""&&p.ram!="native"&&!MemorySizes.Contains(p.ram)))
                throw new Exception("请选择有效的屏幕分辨率和设备内存。");
        }else if(p.screen!=""||p.ram!="")throw new Exception("指定屏幕和设备内存需要 Chromix 内核。");
        if(!Engines.IsFingerprint(p.engine)){
            if(p.seed!=0||p.cpu!=""||p.timezone!=""||p.varyCanvas||p.nativeAudio||p.nativeGpu||p.varyFonts||p.nativeRects)
                throw new Exception("当前浏览器不支持设备指纹配置。");
            return;
        }
        if(p.seed<=0)throw new Exception("环境缺少有效指纹，请重新生成。");
        if((p.cpu!=""&&!(p.engine==Engines.FpKey&&p.cpu=="native")&&!Threads.Any(n=>n.ToString()==p.cpu))||!Zones.Contains(p.timezone))
            throw new Exception("请选择有效的处理器数量和时区。");
    }
    public static string Arguments(Profile p){
        Check(p);
        if(!Engines.IsFingerprint(p.engine))return "";
        // Chromix 157 uses seeded defaults if omitted. Zero selects the native getter.
        var args=" --fingerprint="+p.seed+" --fingerprint-platform=windows --fingerprint-hardware-concurrency="+(p.cpu=="native"?0:Count(p));
        if(p.engine==Engines.FpKey){
            var dims=Screen(p).Split('x');
            args+=" --fingerprint-screen-width="+dims[0]+" --fingerprint-screen-height="+dims[1]+
                " --fingerprint-device-memory="+(p.ram=="native"?"0":Memory(p))+" --fingerprint-taskbar-height="+TaskbarHeight;
            if(p.timezone!="")args+=" --fingerprint-timezone="+p.timezone;
            if(p.lang!="")args+=" --fingerprint-locale="+p.lang;
            if(!p.nativeAudio)args+=" --fingerprint-audio-render=isolated";
            if(p.varyCanvas&&!p.blockCanvas)args+=" --fingerprint-pixel-noise=seeded";
            if(p.varyFonts){
                string families=BaseFonts+(p.seed%2==0?"":",Tahoma,Calibri");
                args+=" --fingerprint-font-policy=restricted --fingerprint-font-whitelist=\""+families+"\"";
            }
            return args;
        }
        if(p.timezone!="")args+=" --timezone="+p.timezone;
        // Even a 0.5 profile with both flags set must never re-enable the broken FPC paths.
        var native=new List<string>{"canvas","font"};
        if(p.nativeAudio)native.Add("audio");
        if(p.nativeGpu)native.Add("gpu");
        if(p.nativeRects)native.Add("clientrects");
        return args+" --disable-spoofing="+String.Join(",",native);
    }
}
