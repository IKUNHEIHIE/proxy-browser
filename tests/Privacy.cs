using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
class Privacy {
    static string Run(string dir,Profile f,bool screenshot){
        var args=Browser.Arguments(f,dir,null).Replace(" --new-window","")+" --headless --hide-scrollbars --window-size=1150,1180 --virtual-time-budget=9000 "+
            (screenshot?"--screenshot=\""+Path.GetFullPath(".work/privacy.png")+"\"":"--dump-dom")+" "+
            Browser.InspectionUrl(Path.GetFullPath("src"),f);
        var info=new ProcessStartInfo(Engines.PathFor(f.engine),args){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
        using(var p=Process.Start(info)){
            p.BeginErrorReadLine();
            var html=p.StandardOutput.ReadToEndAsync();
            if(!p.WaitForExit(27000)){p.Kill();throw new Exception("timeout");}
            if(p.ExitCode!=0)throw new Exception("exit code "+p.ExitCode);
            return html.Result;
        }
    }
    static bool Desktop(string dir,Profile f){
        // No external page or CDP. Only the temporary inspection page sets its test result in the title.
        string page=File.ReadAllText(Path.Combine("src","inspect.html")).Replace(
            "document.body.dataset.worker=worker?'ready':'missing'",
            "document.title='Islet-check-'+total+'-'+fail+'-'+(worker?'worker':'missing')+'-'+Array.from(document.querySelectorAll('tbody tr')).map((r,i)=>r.querySelector('.fail')?i+':'+r.cells[2].textContent+'/'+r.cells[3].textContent:'').filter(String).join(',')");
        File.WriteAllText(Path.Combine(dir,"inspect.html"),page,new UTF8Encoding(false));
        f.id=Guid.NewGuid().ToString("N");
        using(var b=new Browser(f,null,dir,null)){
            try{
                for(int i=0;i<80&&b.Alive;i++){
                    System.Threading.Thread.Sleep(200);b.proc.Refresh();
                    string t=b.proc.MainWindowTitle;
                    if(t.Contains("Islet-check-")){
                        Console.WriteLine("Desktop "+f.engine+" "+t);
                        return t.Contains("Islet-check-"+(f.engine==Engines.FpKey?16:f.engine==Engines.LegacyKey?10:9)+"-0-worker");
                    }
                }
                Console.WriteLine("Desktop no result for "+f.engine);return false;
            }finally{b.Close();b.proc.WaitForExit(6000);}
        }
    }
    static int Main(string[] args){
        var dir=Path.GetFullPath(Path.Combine(".work","privacy-"+Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(dir);
        int errors=0;
        foreach(var e in Engines.List()){
            bool fp=Engines.IsFingerprint(e.key);
            if(e.key==Engines.LegacyKey&&!args.Contains("--desktop")){
                Console.WriteLine("FPC 150: use privacy.cmd --desktop and fingerprint.cmd (headless dump unavailable)");
                continue;
            }
            if(fp)Engines.VerifyFingerprintEngine(e.key);
            for(int pass=0;pass<=2;pass++){
                bool strict=pass==1;
                bool daily=pass==2;
                var p=new Profile{engine=e.key,name="fixture",network=daily?"system":"direct",noGL=strict,strictGL=strict,blockCanvas=strict,blockDevices=strict||daily,blockXR=strict||daily,reduceMotion=strict,
                    lang=strict?"de-DE":"",zoom=strict?"1.25":""};
                if(fp){p.seed=128;p.varyCanvas=p.varyFonts=true;}
                p.Check(new Data());
                if(args.Contains("--desktop")){
                    if(strict&&!Desktop(dir,p))errors++;
                    continue;
                }
                var folder=Path.Combine(dir,e.key+"-"+pass);
                string html=Run(folder,p,false);
                string rows=Regex.Match(html,@"<tbody\b[^>]*>(.*?)</tbody>",RegexOptions.Singleline).Groups[1].Value;
                Console.WriteLine(e.key+" "+(strict?"privacy":daily?"daily":"legacy")+" "+Regex.Match(html,@"<body[^>]*>").Value);
                Console.WriteLine(Regex.Replace(rows,"<[^>]+>"," ").Trim());
                if(!html.Contains("data-worker=\"ready\"")||!html.Contains("data-mismatch=\"0\"")||
                    !html.Contains("data-checks=\""+((strict?9:daily?2:0)+(fp?(strict?7:8):0))+"\"")||
                    (!strict&&!rows.Contains("允许"))){errors++;Console.WriteLine("FAIL");}
                if(e.pinned&&strict)Run(folder,p,true);
            }
        }
        return errors==0?0:1;
    }
}

