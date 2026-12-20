using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class FingerprintTest {
    static void Require(bool ok,string text){
        if(!ok)throw new Exception(text);
        Console.WriteLine("PASS "+text);
    }
    static void Reject(Action fn,string text){
        try{fn();}catch(Exception){Console.WriteLine("PASS "+text);return;}
        throw new Exception(text);
    }
    static string[] Launch(string dir,Profile f){
        // Observe the real desktop page through its test-only title. No debugging port.
        using(var b=new Browser(f,null,dir,null)){
            try{
                for(int i=0;i<80&&b.Alive;i++){
                    Thread.Sleep(200);b.proc.Refresh();
                    var title=b.proc.MainWindowTitle;
                    if(!title.StartsWith("IsletFP|"))continue;
                    var fields=title.Split('|');
                    Console.WriteLine(title);
                    if(fields.Length<17||fields[1]!="0"||fields[2]!="true"||fields[3]!=Fingerprint.Count(f).ToString()
                        ||fields[4]!=f.timezone||fields[5].Length!=8||fields[6].Length!=8||fields[7]!=fields[8]||fields[7].Length!=8
                        ||fields[9]!="true"||fields[10]!="true"||fields[15]!="true")
                        throw new Exception("Page/worker readout mismatch");
                    if(f.engine==Engines.FpKey&&(fields[11]!=Fingerprint.Screen(f)||fields[12]!=Fingerprint.Memory(f)))
                        throw new Exception("Unexpected display or RAM");
                    return fields.Take(13).ToArray();
                }
                throw new Exception("Desktop measurement timed out");
            }finally{
                b.Close();
                if(!b.proc.WaitForExit(10000))throw new Exception("Browser did not close");
            }
        }
    }
    static int Main(string[] args){
        try{
            if(args.Contains("--install"))Engines.Install(Engines.FpKey);
            Engines.PathFor(Engines.FpKey);
            Engines.VerifyFingerprintEngine(Engines.FpKey);
            string dir=Path.GetFullPath(".work/fp-"+Guid.NewGuid().ToString("N"));
            var w=new Workspace(dir);
            var json=new JavaScriptSerializer();
            Action<object> send=request=>w.Dispatch(json.Serialize(request));
            Reject(()=>Engines.VerifyPackage("src/inspect.html"),"reject invalid SHA-256");
            var badZip=Path.Combine(dir,"bad.zip");
            using(var z=ZipFile.Open(badZip,ZipArchiveMode.Create))z.CreateEntry(@"chromix\..\escaped.txt");
            Reject(()=>Engines.Extract(badZip,Path.Combine(dir,"unpack"),true),"reject backslash traversal");
            Require(!File.Exists(Path.Combine(dir,"escaped.txt")),"no escaped archive entries");
            var items=Enumerable.Range(1,200).Select(n=>new {name="Test "+n,engine=Engines.FpKey,seed=42}).ToArray();
            send(new{op="add",items});
            var profiles=new Workspace(dir).data.profiles;
            Require(profiles.Count==200&&profiles.All(p=>p.seed>0)&&profiles.Select(p=>p.seed).Distinct().Count()==200,"200 independent persisted seeds");
            var first=profiles[0];
            int seed=first.seed;
            first.seed=0;first.name="Renamed";
            send(new{op="save",profile=first});
            Require(w.data.profiles[0].seed==seed,"ordinary edit preserves seed");
            send(new{op="save",profile=first,rotate=true});
            Require(w.data.profiles[0].seed!=seed&&w.data.profiles[0].id==first.id,"rotate preserves profile ID");
            first.timezone="UTC --bad";
            Reject(()=>send(new{op="save",profile=first}),"reject invalid timezone");
            first.timezone="UTC";first.cpu="8 --bad";
            Reject(()=>send(new{op="save",profile=first}),"reject invalid CPU");
            first.cpu="";first.screen="1920x1080 --bad";
            Reject(()=>send(new{op="save",profile=first}),"reject invalid screen");
            first.screen="";first.ram="3";
            Reject(()=>send(new{op="save",profile=first}),"reject invalid memory");
            Reject(()=>Fingerprint.Check(new Profile{engine="Chrome",ram="8"}),"no pretend override in Chrome");
            Reject(()=>Fingerprint.Check(new Profile{engine=Engines.LegacyKey,seed=1,screen="1280x720"}),"no pretend override in FPC");
            Reject(()=>send(new{op="save",profile=new {name="Legacy",engine="Chrome",cpu="8"}}),"reject unsupported engine");
            var page=File.ReadAllText("src/inspect.html").Replace("document.body.dataset.worker=worker?'ready':'missing'",
                "document.title=['IsletFP',fail,!!worker&&main.cpu===worker.cpu&&main.zone===worker.zone&&main.pixels===worker.pixels&&main.renderer===worker.renderer,main.cpu,main.zone,main.pixels,audio,main.fonts,worker?.fonts,main.tiny==='允许'&&worker?.tiny==='允许',main.memory===worker?.memory,screen.width+'x'+screen.height,main.memory,main.ms,worker?.ms,matches,''].join('|')");
            File.WriteAllText(Path.Combine(dir,"inspect.html"),page,new UTF8Encoding(false));
            var current=new Workspace(dir).data.profiles[0];
            current.timezone="Asia/Shanghai";
            current.varyCanvas=current.varyFonts=true;
            send(new{op="save",profile=current});
            var persisted=Launch(dir,new Workspace(dir).data.profiles[0]);
            Require(persisted[7]==persisted[8]&&persisted.SequenceEqual(Launch(dir,new Workspace(dir).data.profiles[0])),"randomized profile, restart and default font agreement");
            var a=new Profile{id=profiles[1].id,engine=Engines.FpKey,seed=128,timezone="Asia/Tokyo",varyCanvas=true,varyFonts=true,screen="1366x768",ram="4",size="1024,768"};
            var b=new Profile{id=profiles[2].id,engine=Engines.FpKey,seed=333,timezone="America/New_York",varyCanvas=true,varyFonts=true,screen="1920x1080",ram="16",zoom="1.25"};
            Require(!Browser.InspectionUrl(dir,a).Contains("seed="),"seed omitted from inspection URL");
            var x=Launch(dir,a);var y=Launch(dir,b);
            Require(x.SequenceEqual(Launch(dir,a)),"stable desktop measurements after restart");
            Require(x[3]!=y[3]&&x[5]!=y[5]&&x[6]!=y[6],"different CPU, pixels and audio");
            Require(x[11]!=y[11]&&x[12]!=y[12],"distinct native screens and memory");
            a.cpu="12";a.ram="8";b.ram="32";a.screen="1280x720";b.screen="2560x1440";
            a.varyCanvas=false;b.varyCanvas=false;
            a.varyFonts=b.varyFonts=false;
            a.nativeAudio=b.nativeAudio=a.nativeGpu=b.nativeGpu=a.nativeRects=b.nativeRects=true;
            var plain=Launch(dir,a);var other=Launch(dir,b);
            Require(plain[3]=="12"&&plain.Skip(5).Take(4).SequenceEqual(other.Skip(5).Take(4)),"manual CPU and restored native outputs");
            Require(plain[5]!=x[5]&&plain[7]!=x[7],"Canvas and font policy change measured outputs");
            if(Engines.List().Any(c=>c.key==Engines.LegacyKey)){
                var old=new Profile{id=profiles[3].id,engine=Engines.LegacyKey,seed=128,timezone="Asia/Tokyo",varyCanvas=true,varyFonts=true};
                Require(Fingerprint.Arguments(old).Contains("--disable-spoofing=canvas,font"),"0.5 compatibility guard");
                Launch(dir,old);
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
