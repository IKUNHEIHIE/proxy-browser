using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Web.Script.Serialization;
using System.Diagnostics;
class LocationTest {
    static void Require(bool value,string name){if(!value)throw new Exception(name);}
    static Profile Custom(string engine){
        return new Profile{id=Guid.NewGuid().ToString("N"),engine=engine,name="test",geo="custom",
            latitude="35.681236",longitude="139.767125",accuracy="1000",geoAllow=true,
            seed=Engines.IsFingerprint(engine)?4321:0};
    }
    static void Run(string dir,Profile p,string expected,bool online=false){
        p.Check(new Data());
        using(var b=new Browser(p,null,dir,null,true)){
            try{
                string title="";
                for(int i=0;i<80&&b.Alive;i++){
                    Thread.Sleep(150);b.proc.Refresh();title=b.proc.MainWindowTitle;
                    if(!title.StartsWith("Result|"))continue;
                    if(online)Require(b.locale!=null&&b.locale.warning=="","IP lookup failed");
                    Console.WriteLine(p.engine+" "+(online?"system IP lookup":title));
                    Require(title.StartsWith("Result|"+expected+"|END"),"unexpected location");
                    return;
                }
                throw new Exception("no result "+title);
            }finally{
                if(b.Alive)b.Close();
                Require(b.proc.WaitForExit(7000),"window close");
            }
        }
    }
    static void CheckPolicy(){
        var p=Custom(Engines.FpKey);
        foreach(var bad in new[]{"91","-91","NaN","Infinity","1e9","","1,5","1 --bad"}){
            p.latitude=bad;
            bool rejected=false;
            try{LocationPolicy.Check(p);}catch(Exception){rejected=true;}
            Require(rejected,"invalid latitude");
        }
        p.geo="ip";p.latitude=p.longitude=p.accuracy="";
        p.ipLang=true;p.ipZone=true;
        int calls=0;
        SessionLocale session;
        var raw="{\"success\":true,\"country_code\":\"JP\",\"timezone\":{\"id\":\"Asia/Tokyo\"},\"latitude\":0,\"longitude\":-2.25}";
        var launch=LocalePolicy.Resolve(p,()=>{calls++;return raw;},out session);
        Require(calls==1&&launch.lang=="ja-JP"&&launch.timezone=="Asia/Tokyo"&&launch.latitude=="0"&&
            launch.longitude=="-2.25"&&launch.accuracy=="25000"&&launch.geoAllow&&launch.geo=="custom","shared lookup");
        Require(p.geo=="ip"&&p.latitude==""&&p.longitude==""&&session.warning=="","transient coordinates");
        foreach(var value in new[]{raw.Replace("-2.25","-181"),raw.Replace("-2.25","null"),raw.Replace("-2.25","\"0\""),"{}","bad"}){
            launch=LocalePolicy.Resolve(p,()=>value,out session);
            Require(launch.geo=="block"&&!launch.geoAllow&&session.warning.Contains("禁止"),"fail closed");
        }
        Console.WriteLine("PASS ranges, shared lookup, no persistence and fail closed");
    }
    static void AdditionalTab(string dir){
        var p=Custom(Engines.FpKey);
        var url=new Uri(Path.Combine(dir,"inspect.html")).AbsoluteUri;
        var info=new ProcessStartInfo(Engines.PathFor(p.engine),Browser.Arguments(p,Path.Combine(dir,p.id),null)+
            " --disable-popup-blocking"){UseShellExecute=false};
        using(var controller=new LocationSession())
        using(var proc=controller.Start(info,p,new[]{url+"#open"})){
            try{
                for(int i=0;i<80&&!proc.HasExited;i++){
                    Thread.Sleep(150);proc.Refresh();
                    if(proc.MainWindowTitle.StartsWith("Next|granted|35.681236|139.767125|1000|END")){
                        Console.WriteLine("PASS additional tab");return;
                    }
                }
                throw new Exception("new tab location mismatch");
            }finally{if(!proc.HasExited)proc.CloseMainWindow();proc.WaitForExit(6500);}
        }
    }
    static int Main(string[] args){
        try{
            CheckPolicy();
            string dir=Path.GetFullPath(".work/location-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"inspect.html"),@"<!doctype html><meta charset=utf-8><title>Location</title>
<script>
(async()=>{
  if(location.hash==='#open'){window.open('inspect.html#next','_blank');return}
  const state=(await navigator.permissions.query({name:'geolocation'})).state;
  const report=v=>document.title=(location.hash==='#next'?'Next|':'Result|')+state+'|'+v+'|END';
  if(state==='prompt'){report('ask');return}
  navigator.geolocation.getCurrentPosition(p=>report(p.coords.accuracy===25000?'IP': [p.coords.latitude,p.coords.longitude,p.coords.accuracy].join('|')),e=>report('error '+e.code),{timeout:5000});
})()
</script>",new UTF8Encoding(false));
            if(args.Contains("--diagnostics")){
                var html=File.ReadAllText("src/inspect.html");
                File.WriteAllText(Path.Combine(dir,"inspect.html"),html.Replace("</body>",@"<script>
                    const t=setInterval(()=>{
                      if(!document.body.dataset.worker)return
                      clearInterval(t)
                      document.querySelector('[data-a=voices]').click()
                      document.querySelector('[data-a=benchmark]').click()
                      const r=setInterval(()=>{
                        const timing=document.querySelector('[data-timing]')
                        const voice=document.querySelector('details summary')||document.querySelector('[role=status]:not([data-timing])')
                        if(!timing||!voice)return
                        clearInterval(r)
                        const cpu=Array.from(document.querySelectorAll('tr')).find(tr=>tr.cells[0].textContent==='逻辑处理器')
                        const matches=cpu.cells[1].innerText===cpu.cells[2].innerText && cpu.cells[1].innerText===cpu.cells[3].innerText
                        document.title='Result|'+document.body.dataset.mismatch+'|'+matches+'|'+timing.textContent.includes('ms')+'|END'
                      },100)
                    },100)
                    </script></body>"));
                foreach(var warp in new[]{false,true}){
                    var p=Custom(Engines.FpKey);
                    p.warp=warp;p.blockMic=p.blockCamera=p.blockLan=true;
                    Run(dir,p,"0|true|true");
                }
                return 0;
            }
            if(args.Contains("--permissions")){
                File.WriteAllText(Path.Combine(dir,"inspect.html"),@"<!doctype html><title>test</title><script>
                Promise.all(['camera','microphone','local-network','loopback-network'].map(async name=>{
                 try{return (await navigator.permissions.query({name})).state}catch{return 'unsupported'}
                })).then(x=>document.title='Result|'+x.join('|')+'|END')</script>");
                foreach(var engine in Engines.List()){
                    if(engine.key==Engines.LegacyKey)continue;
                    var p=Custom(engine.key);p.geo=p.latitude=p.longitude=p.accuracy="";p.geoAllow=false;
                    p.blockMic=p.blockCamera=p.blockLan=true;
                    Run(dir,p,"denied|denied|denied|denied");
                }
                return 0;
            }
            if(args.Contains("--system")){
                var auto=Custom(Engines.FpKey);
                auto.geo="ip";auto.latitude=auto.longitude=auto.accuracy="";auto.network="system";
                auto.ipLang=auto.ipZone=true;
                Run(dir,auto,"granted|IP",true);
                return 0;
            }
            AdditionalTab(dir);
            foreach(var e in Engines.List()){
                if(!args.Contains("--all")&&e.key!=Engines.FpKey)continue;
                var p=Custom(e.key);
                Run(dir,p,"granted|35.681236|139.767125|1000");
                p.geoAllow=false;Run(dir,p,"prompt|ask");
                p.geo="block";p.latitude=p.longitude=p.accuracy="";
                Run(dir,p,"denied|error 1");
            }
            return 0;
        }catch(Exception ex){Console.WriteLine("FAIL "+ex);return 1;}
    }
}
