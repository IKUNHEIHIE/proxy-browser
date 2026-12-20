using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// Only allow complete, tested Chromium output profiles. No user-supplied switch values.
static class GraphicsPolicy {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct DisplayDevice {
        public int size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string label;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name,int index,ref DisplayDevice device,int flags);

    internal class Model {
        public string name,architecture;
    }
    static IEnumerable<string> Displays(){
        for(int i=0;i<64;i++){
            var d=new DisplayDevice{size=Marshal.SizeOf(typeof(DisplayDevice))};
            if(!EnumDisplayDevices(null,i,ref d,0))yield break;
            if((d.flags&8)==0)yield return d.label;
        }
    }
    // Match the machine's hardware family; the UI additionally checks the active WebGPU adapter.
    internal static Model[] Catalog(IEnumerable<string> labels){
        var models=new List<Model>();
        foreach(var label in labels.Distinct()){
            var m=Regex.Match(label??"",@"\bNVIDIA GeForce RTX ([345]0)\d{2}\b",RegexOptions.IgnoreCase);
            if(!m.Success)continue;
            string generation=m.Groups[1].Value;
            string arch=generation=="50"?"blackwell":generation=="40"?"ada-lovelace":"ampere";
            bool laptop=label.IndexOf("Laptop",StringComparison.OrdinalIgnoreCase)>=0;
            var variants=laptop && generation=="30"?new[]{"60","70","80"}:new[]{"60","70","80","90"};
            foreach(var variant in variants){
                var name="NVIDIA GeForce RTX "+generation+variant+(laptop?" Laptop GPU":"");
                if(!models.Any(x=>x.name==name))models.Add(new Model{name=name,architecture=arch});
            }
        }
        return models.ToArray();
    }
    public static Model[] Models(){return Catalog(Displays());}
    static Model Resolve(Profile p){
        if(p.gpuModel=="")return null;
        if(p.engine!=Engines.FpKey||p.warp||p.noGPU||p.noGL||p.strictGL)
            throw new Exception("自定义显卡需要 Chromix 硬件渲染，不能与 WARP 或 3D 限制同时使用。");
        var model=Models().FirstOrDefault(x=>x.name==p.gpuModel);
        if(model==null)throw new Exception("此型号与当前电脑的显卡系列不匹配。请重新选择图形设置。");
        return model;
    }
    static string ColorSwitch(string name){
        switch(name){
            case "": return "";
            case "srgb": return "srgb";
            case "p3": return "display-p3-d65";
            case "hdr10": return "hdr10";
            default: throw new Exception("无效的色彩模式，请重新选择。");
        }
    }
    public static Model Check(Profile p){
        ColorSwitch(p.colorProfile);
        if(p.engine==Engines.LegacyKey && (p.warp || p.colorProfile!=""))
            throw new Exception("旧版 FPC 不支持新版图形设置，请复制为其他内核的环境。");
        if(p.warp && (p.noGL || p.strictGL || p.noGPU))
            throw new Exception("WARP 需要启用图形进程和 WebGL。请先解除冲突的 3D 限制。");
        return Resolve(p);
    }
    public static string Arguments(Profile p){
        var m=Check(p);
        string color=ColorSwitch(p.colorProfile);
        string hardware="";
        if(m!=null){
            // Use public WebGL presentation hints only, retaining Dawn and driver feature limits.
            hardware=" --use-angle=d3d11 --fingerprint-gpu-backend=compatibility"+
                " --fingerprint-gpu-vendor=\"Google Inc. (NVIDIA)\""+
                " --fingerprint-gpu-renderer=\"ANGLE (NVIDIA, "+m.name+" Direct3D11 vs_5_0 ps_5_0, D3D11)\"";
        }
        // ANGLE delegates D3D11 to Windows' CPU renderer without changing OS settings.
        return (p.warp?" --use-angle=d3d11-warp":hardware)+
            (color==""?"":" --force-color-profile="+color);
    }
    public static string Inspection(Profile p){
        var m=Check(p);
        return (p.warp?"&warp=1":"")+(p.noGPU||p.strictGL?"&gpuDisabled=1":"")+
            (p.engine==Engines.FpKey&&p.varyFonts?"&fontPolicy=limited":"")+
            (p.colorProfile==""?"":"&color="+p.colorProfile)+
            (m==null?"":"&model="+Uri.EscapeDataString(m.name)+"&arch="+m.architecture);
    }
}
