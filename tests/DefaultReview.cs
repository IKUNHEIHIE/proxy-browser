using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
// Launch the same saved profile twice with a simulated locale, then force a failed lookup.
class DefaultReview {
    static int Main(string[] args) {
        var dir=Path.GetFullPath(args[0]);
        var w=new Workspace(dir);
        if(args.Length==1) {
            File.WriteAllText(Path.Combine(dir,"state.json"),w.Dispatch("{\"op\":\"state\"}"));
            return 0;
        }
        w.Dispatch(File.ReadAllText(Path.Combine(dir,"forms.json")));
        foreach(var saved in w.data.profiles.OrderBy(f=>f.number)){
            Console.WriteLine(saved.name+" "+saved.engine+" / system="+saved.network+" ipLang="+saved.ipLang+" ipZone="+saved.ipZone+" geo="+(saved.geo==""?"native":saved.geo)+" WARP="+saved.warp+" "+saved.colorProfile);
            int attempts=3;
            for(int i=0;i<attempts;i++) {
                var p=new Workspace(dir).data.profiles.Single(x=>x.id==saved.id);
                if(!p.portGuard||p.portAllow!="")throw new Exception("Unexpected port defaults");
                // Only this per-launch test copy may reach the loopback report collector.
                p.portAllow=new Uri(args[1]).Port.ToString(CultureInfo.InvariantCulture);
                SessionLocale session;
                bool offline=i==2;
                var launch=LocalePolicy.Resolve(p,()=>offline?"{}":"{\"success\":true,\"latitude\":35.6,\"longitude\":139.7,\"country_code\":\"JP\",\"timezone\":{\"id\":\"Asia/Tokyo\"}}",out session);
                if(offline&&(session.warning==""||launch.lang==""||p.lang!=""||p.timezone!=""))
                    throw new Exception("Fallback not explicit or persisted unexpectedly");
                if(offline&&LocalePolicy.Languages.Contains(CultureInfo.CurrentUICulture.Name)&&launch.lang!=CultureInfo.CurrentUICulture.Name)
                    throw new Exception("Fallback did not use system language");
                var url=args[1]+"/"+p.name+"-"+i+new Uri(Browser.InspectionUrl(dir,launch)).Fragment;
                using(var browser=new Browser(launch,null,dir,url)){
                    try{
                        bool success=false;
                        for(int n=0;n<110&&browser.Alive;n++){
                            Thread.Sleep(150);browser.proc.Refresh();
                            if(browser.proc.MainWindowTitle.StartsWith("LocalAuditDone")){success=true;break;}
                        }
                        if(!success)throw new Exception("local report missing for "+p.name);
                    } finally {
                        browser.Close();
                        if(!browser.proc.WaitForExit(8000))throw new Exception("window remains open");
                    }
                }
            }
        }
        return 0;
    }
}
