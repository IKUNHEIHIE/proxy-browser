using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
class EngineTest {
    public static int Main(){
        try{
            string tmp=Path.Combine(Path.GetFullPath(".work"),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            string bad=Path.Combine(tmp,"invalid.zip");
            using(var z=ZipFile.Open(bad,ZipArchiveMode.Create))z.CreateEntry("chrome-win64/../escaped.txt");
            try{Engines.Extract(bad,Path.Combine(tmp,"target"));throw new Exception("Unsafe zip accepted");}catch(InvalidDataException){}
            Console.WriteLine("PASS zip traversal rejected");
            var stable=Engines.Stable();
            Console.WriteLine("Official Stable "+stable);
            Engines.Install(stable);
            var exe=Engines.PathFor("CFT "+stable);
            Console.WriteLine("Installed "+exe);
            if(!Engines.List().Any(x=>x.key=="CFT "+stable))throw new Exception("not listed");
            var f=new Profile{name="Version pin",engine="CFT "+stable};
            f.Check(new Data());
            var path=Path.Combine(tmp,"local.html");
            File.WriteAllText(path,"<strong>Islet-ok</strong>");
            using(var p=Process.Start(new ProcessStartInfo(exe,Browser.Arguments(f,Path.Combine(tmp,"user"),null).Replace(" --new-window","")+" --headless --disable-gpu --dump-dom "+new Uri(path).AbsoluteUri){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
                var output=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(25000)){p.Kill();throw new Exception("Browser timeout");}
                if(!output.Result.Contains("Islet-ok"))throw new Exception("page failed");
            }
            Console.WriteLine("PASS pinned launch");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
