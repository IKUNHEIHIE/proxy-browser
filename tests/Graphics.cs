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
    static void Diagnostics(string root,string html,string marker){
        string script=@"if(!window.testing){
          window.testing=true
          setTimeout(async()=>{
            try{
              const code=()=>document.querySelector('[data-baseline-code]')?.dataset.baselineCode
              const action=opts.get('test')
              const before=code()
              if(!worker||fontDiff===null||fontDiff.length||fail)throw Error('page or Worker mismatch')
              if(action==='save'||action==='other'){
                if(before)throw Error('unexpected baseline')
                document.querySelector('[data-a=saveBaseline]').click()
              }else if(action==='clear')document.querySelector('[data-a=clearBaseline]').click()
              const measure=action==='performance'||action==='change'
              if(measure)document.querySelector('[data-a=benchmark]').click()
              for(let i=0;i<80;i++){
                await new Promise(r=>setTimeout(r,50))
                if(!measure||document.querySelector('[data-timing]'))break
              }
              const timing=document.querySelector('[data-timing]')?.innerText||''
              if(measure&&!timing.includes('ms'))throw Error('benchmark failed')
              const difference=document.querySelector('.comparison')?.innerText||''
              if(action==='change'&&!difference.includes('文本宽度摘要'))throw Error('font restriction not reflected in measurements')
              document.title=['ReportOK',before,code(),mode,path,background,fontMode,main.renderer,timing,document.querySelector('.comparison')?'changed':'same','END'].join('|')
            }catch(e){document.title='ReportError '+e.message}
          },100)
        }";
        File.WriteAllText(Path.Combine(root,"inspect.html"),html.Replace(marker,script),new UTF8Encoding(false));
        var a=new Profile{id=Guid.NewGuid().ToString("N"),engine=Engines.FpKey,seed=128,network="direct",
            varyCanvas=true,colorProfile="srgb",blockDevices=true,blockXR=true};
        string args=Browser.Arguments(a,"test",null);
        Require(!args.Contains("use-angle")&&!args.Contains("disable-gpu")&&!args.Contains("fingerprint-font"),"Forced rendering or font restriction");
        string saved=null;
        foreach(string action in new[]{"save","other","performance","change","clear","empty"}){
            var p=action=="other"?new Profile{id=Guid.NewGuid().ToString("N"),engine=Engines.FpKey,seed=234,network="direct"}:a;
            p.warp=p.varyFonts=action=="change";
            using(var browser=new Browser(p,null,root,Browser.InspectionUrl(root,p)+"&test="+action)){
                try{
                    string title="";
                    for(int i=0;i<100&&browser.Alive;i++){
                        Thread.Sleep(160);browser.proc.Refresh();title=browser.proc.MainWindowTitle;
                        if(title.StartsWith("ReportError")||title.StartsWith("ReportOK|")&&title.Contains("|END"))break;
                    }
                    Console.WriteLine(action+" "+title);
                    Require(title.StartsWith("ReportOK|")&&title.Contains("|END"),"Diagnostic page failed");
                    var fields=title.Split('|');
                    Require(fields[4]==fields[5],"WebGL page and worker paths differ");
                    if(action=="save"){saved=fields[2];Require(saved.Length==8,"Missing saved baseline");}
                    if(action=="other")Require(fields[2].Length==8&&fields[2]!=saved,"Shared baseline");
                    if(action=="performance"||action=="change"||action=="clear")Require(fields[1]==saved,"Lost baseline");
                    if(action=="performance")Require(fields[9]=="same","Unexpected change across restart");
                    if(action=="change")Require(fields[4]=="软件渲染"&&fields[6]=="限制字体"&&fields[9]=="changed","WARP or comparison");
                    else Require(fields[3]=="浏览器自动"&&fields[6]=="浏览器默认","Unexpected settings");
                    if(action=="clear"||action=="empty")Require(fields[2]=="","Clear failed");
                }finally{
                    browser.Close();
                    Require(browser.proc.WaitForExit(9000),"Window did not close");
                }
            }
        }
        Console.WriteLine("PASS diagnostic page, two profiles, restart, software rendering, performance and clear");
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
            if(options.Contains("--diagnostics")){Diagnostics(root,html,marker);return 0;}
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

