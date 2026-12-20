using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Threading;
partial class App {
    public static int TestUI(){
        string path=Path.GetFullPath(@".work\ui-"+Guid.NewGuid().ToString("N"));
        Core.Inspect();ws=new Workspace(path);
        LoadUI();
        var argv=Environment.GetCommandLineArgs();
        string mode=argv.Length>1?argv[1]:"env";
        if(Array.IndexOf(new[]{"env","compact","batch","assign","templates","diagnose","editor","privacy","hardware","location","launch","proxy","empty","narrow","small","monitor","about","setup"},mode)<0)return 3;
        if(mode=="setup"){
            Engines.Root=Path.Combine(path,"engines");
            XrayManager.Root=Path.Combine(path,"xray");
            Core.Inspect();
        }else ws.Dispatch("{\"op\":\"finishSetup\"}");
        assets["/app.js"]=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(assets["/app.js"])+"\n;window.testView='"+mode+"';\n"+File.ReadAllText("tests/ui.js"));
        string size=mode=="narrow"?"980,740":mode=="compact"?"640,675":mode=="small"?"750,720":"1360,860";
        listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        address="127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
        new Thread(Listen){IsBackground=true}.Start();
        if(mode=="launch"||mode=="diagnose"){
            ws.data.networkOptions.enabled=false;
            File.Copy("src/inspect.html",Path.Combine(path,"inspect.html"));
            using(var manager=Show()){
                try{
                    for(int i=0;i<250&&!manager.HasExited;i++){
                        Thread.Sleep(150);
                        lock(ws){
                            if(ws.data.groups.Contains("UI-PASS")){
                                Console.WriteLine("PASS workbench preflight, launch and close");return 0;
                            }
                        }
                        manager.Refresh();
                        if(manager.MainWindowTitle.StartsWith("Islet-ERROR")){
                            Console.WriteLine(manager.MainWindowTitle);return 1;
                        }
                    }
                    Console.WriteLine("Workbench timed out");return 1;
                }finally{
                    lock(ws)foreach(var b in ws.running.Values)if(b.Alive)b.Close();
                    if(!manager.HasExited){manager.CloseMainWindow();manager.WaitForExit(5000);}
                    listener.Stop();
                }
            }
        }
        var file=Path.GetFullPath(@".work\ui-"+mode+".png");
        string args=Browser.Common(Path.Combine(path,"browser"))+" --headless --no-proxy-server --disable-gpu --hide-scrollbars --force-prefers-reduced-motion --window-size="+size+" --virtual-time-budget=18000 --screenshot=\""+file+"\" http://"+address+"/#"+token;
        var proc=Process.Start(new ProcessStartInfo(Browser.Paths["Edge"],args){UseShellExecute=false,CreateNoWindow=true});
        if(!proc.WaitForExit(30000)){proc.Kill();return 2;}
        listener.Stop();
        Console.WriteLine("Test workspace: "+path);
        Console.WriteLine("Profiles: "+ws.data.profiles.Count+" / Nodes: "+ws.data.nodes.Count);
        return ws.data.groups.Contains("UI-PASS")?0:1;
    }
}
class UiTest{public static int Main(){return App.TestUI();}}

