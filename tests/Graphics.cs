using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class GraphicsTest {
    static void Require(bool ok,string message){
        if(!ok)throw new Exception(message);
    }
    static void Reject(Profile profile){
        try{Browser.Arguments(profile,"fixture",null);}
        catch(Exception){return;}
        throw new Exception("Accepted invalid graphics settings");
    }
    static string Read(string root, Profile p){
        using(var browser=new Browser(p,null,root,Browser.InspectionUrl(root,p))){
            try{
                for(int i=0;i<100&&browser.Alive;i++){
                    Thread.Sleep(150);
                    browser.proc.Refresh();
                    string title=browser.proc.MainWindowTitle;
                    if(!title.StartsWith("IsletGraphics|")||!title.Contains("|END"))continue;
                    string[] fields=title.Split('|');
                    Console.WriteLine(p.engine+" "+p.colorProfile+" "+title);
                    Require(fields.Length>=10&&fields[1]=="0"&&fields[2]=="true","Graphics mismatch");
                    if(p.gpuModel!="")Require(fields[10]=="true"&&fields[11]=="true","WebGPU or renderer check failed");
                    if(p.warp)Require(fields[3]=="true"&&fields[4]=="true","Expected WARP on both APIs in page and worker");
                    if(p.colorProfile!=""){
                        Require(fields[5]==(p.colorProfile=="hdr10"?"30":"24"),"Unexpected depth");
                        Require(fields[6]==(p.colorProfile=="srgb"?"sRGB":"P3"),"Unexpected gamut");
                        Require(fields[7]==(p.colorProfile=="hdr10"?"HDR":"SDR"),"Unexpected dynamic range");
                    }
                    Require(int.Parse(fields[8])>=(p.warp?2:0)+(p.colorProfile!=""?5:0),"Skipped checks");
                    return string.Join("|",fields.Take(9));
                }
                throw new Exception("No result for "+p.engine);
            }finally{
                browser.Close();
                Require(browser.proc.WaitForExit(9000),"Window did not close");
            }
        }
    }
    static void LibraryCheck(string root){
        // This third-party reader belongs to the test suite only. It is never embedded into Islet.
        File.Copy("node_modules/@fingerprintjs/fingerprintjs/dist/fp.min.js",Path.Combine(root,"fp.min.js"));
        File.Copy("tests/graphics.html",Path.Combine(root,"graphics.html"));
        var url=new Uri(Path.Combine(root,"graphics.html")).AbsoluteUri;
        var models=GraphicsPolicy.Models();
        var cases=new List<string>{"","srgb","p3","hdr10"};
        if(models.Length>0)cases.Add("hardware");
        foreach(string color in cases){
            var p=new Profile{id=Guid.NewGuid().ToString("N"),engine=Engines.FpKey,seed=128,warp=color!="",
                varyCanvas=true,varyFonts=true,colorProfile=color,network="direct"};
            if(color=="hardware"){p.warp=false;p.colorProfile="srgb";p.gpuModel=models[0].name;}
            using(var b=new Browser(p,null,root,url)){
                try{
                    string title="";
                    for(int i=0;i<100&&b.Alive;i++){
                        Thread.Sleep(150);b.proc.Refresh();title=b.proc.MainWindowTitle;
                        if(title.StartsWith("IsletLibrary|")&&title.Contains("|END"))break;
                    }
                    Require(title.StartsWith("IsletLibrary|")&&title.Contains("|END"),"FingerprintJS did not report");
                    Console.WriteLine((color!=""?color:"native")+" "+title);
                    if(color=="hardware")Require(title.StartsWith("IsletLibrary|24|srgb|false|false|Google Inc. (NVIDIA)|")&&
                        title.Contains(p.gpuModel+" Direct3D11"),"FingerprintJS hardware renderer mismatch");
                    if(!p.warp)continue;
                    string expected=color=="srgb"?"24|srgb|false":color=="p3"?"24|p3|false":"30|p3|true";
                    Require(title.StartsWith("IsletLibrary|"+expected+"|true|"),"Unexpected third-party graphics readout");
                }finally{
                    b.Close();
                    Require(b.proc.WaitForExit(9000),"Test window did not close");
                }
            }
        }
        Console.WriteLine("PASS FingerprintJS "+cases.Count+" local configurations");
    }
    static int Main(string[] options){
        try{
            var js=new JavaScriptSerializer();
            var old=js.Deserialize<Profile>("{\"engine\":\"Chrome\"}");
            string args=Browser.Arguments(old,"fixture",null);
            Require(!args.Contains("use-angle")&&!args.Contains("force-color-profile"),"Legacy default changed");
            Reject(new Profile{warp=true,noGL=true});
            Reject(new Profile{warp=true,strictGL=true});
            Reject(new Profile{warp=true,noGPU=true});
            Reject(new Profile{colorProfile="srgb --invalid"});
            Reject(new Profile{colorProfile=null});
            Reject(new Profile{engine=Engines.LegacyKey,seed=1,warp=true});
            Reject(new Profile{engine="Chrome",gpuModel="unknown"});
            Reject(new Profile{engine=Engines.FpKey,seed=1,gpuModel="unknown --invalid"});
            var models=GraphicsPolicy.Models();
            if(models.Length>0){
                Reject(new Profile{engine=Engines.FpKey,seed=1,gpuModel=models[0].name,warp=true});
                Reject(new Profile{engine=Engines.FpKey,seed=1,gpuModel=models[0].name,noGPU=true});
            }
            string root=Path.GetFullPath(".work/graphics-"+Guid.NewGuid().ToString("N"));
            var ws=new Workspace(root);
            if(options.Contains("--fingerprintjs")){LibraryCheck(root);return 0;}
            const string marker="document.body.dataset.worker=worker?'ready':'missing'";
            string html=File.ReadAllText("src/inspect.html");
            Require(html.Contains(marker),"Missing report hook");
            string report=@"const ok=k=>!!worker&&/Microsoft Basic Render Driver/i.test(main[k])&&worker[k]===main[k]
                const match=r=>!!model&&graphicsStatus(r,model)==='型号与架构相容'
                document.title=['IsletGraphics',fail,!!worker,ok('renderer'),ok('renderer2'),screen.colorDepth,gamut,range('dynamic-range'),total,range('video-dynamic-range'),match(main),match(worker),main.adapter.vendor,main.adapter.architecture,main.renderer,'END'].join('|')";
            File.WriteAllText(Path.Combine(root,"inspect.html"),html.Replace(marker,report),new UTF8Encoding(false));
            if(options.Contains("--hardware")){
                Require(models.Length>0,"No supported RTX family found");
                foreach(var model in models){
                    var item=new Profile{engine=Engines.FpKey,name="GPU test",gpuModel=model.name,colorProfile="srgb",
                        blockDevices=true,blockXR=true,varyCanvas=true,varyFonts=true,network="direct"};
                    ws.Dispatch(js.Serialize(new{op="save",profile=item}));
                    var p=new Workspace(root).data.profiles[0];
                    Require(p.gpuModel==model.name&&!p.warp,"Persisted GPU selection");
                    var result=Read(root,p);
                    if(model==models[0])Require(result==Read(root,p),"Hardware restart changed");
                }
                Console.WriteLine("PASS "+models.Length+" hardware models, WebGL 1/2 and WebGPU on page and worker");
                return 0;
            }
            int count=0;
            foreach(var engine in Engines.List().Where(x=>x.key!=Engines.LegacyKey)){
                foreach(string color in new[]{"srgb","p3","hdr10"}){
                    var item=new Profile{engine=engine.key,name="Graphics test",warp=true,colorProfile=color,
                        blockDevices=true,blockXR=true,network="system",varyFonts=engine.key==Engines.FpKey,varyCanvas=engine.key==Engines.FpKey};
                    ws.Dispatch(js.Serialize(new{op="save",profile=item}));
                    var saved=new Workspace(root).data.profiles[0];
                    Require(saved.warp&&saved.colorProfile==color,"Lost graphics settings");
                    var first=Read(root,saved);
                    if(color=="srgb"&&engine.key==Engines.FpKey){
                        Require(first==Read(root,saved),"Unstable restart");
                        saved.warp=false;
                        Read(root,saved);
                    }
                    count++;
                }
            }
            Require(count>0,"No engines");
            Console.WriteLine("PASS "+count+" desktop graphics configurations, legacy defaults and invalid input");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
}

