using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed partial class LocationSession {
    internal Map[] Pages(){
        return ((System.Collections.IEnumerable)Ask("Target.getTargets",new{})["targetInfos"]).Cast<Map>()
            .Where(x=>x["type"].Equals("page")).ToArray();
    }
    internal void AddTab(string url){Ask("Target.createTarget",new{url});}
    internal void CloseTab(string url){Ask("Target.closeTarget",new{targetId=Pages().Single(x=>url.Equals(x["url"]))["targetId"]});}
}
class TabTest {
    static void Serve(TcpListener listener){
        try{
            while(true){
                var client=listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(_=>{
                    using(client)try{
                        client.ReceiveTimeout=3000;
                        var stream=client.GetStream();
                        var reader=new StreamReader(stream,Encoding.ASCII);
                        while(!String.IsNullOrEmpty(reader.ReadLine())){}
                        var body=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nConnection: close\r\n\r\n<title>TabReady</title>");
                        stream.Write(body,0,body.Length);
                    }catch(IOException){}
                });
            }
        }catch(SocketException){}catch(ObjectDisposedException){}
    }
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Expect(Browser b,params string[] pages){
        string[] actual=null;
        for(int i=0;i<36;i++){
            Thread.Sleep(150);
            var open=b.location.Pages();
            actual=open.Select(x=>(string)x["url"]).OrderBy(s=>s).ToArray();
            if(open.Any(x=>!x["title"].Equals("TabReady")))continue;
            if(actual.SequenceEqual(pages.OrderBy(s=>s)))return;
        }
        throw new Exception("Unexpected tabs: "+String.Join(", ",actual));
    }
    static void Visit(string dir,Profile p,Action<Browser> check){
        using(var b=new Browser(p,null,dir,null,false,true)){
            try{check(b);Thread.Sleep(1000);}
            finally{
                if(b.Alive){b.proc.Refresh();b.proc.CloseMainWindow();}
                Check(b.proc.WaitForExit(9000),"Close timeout");
            }
        }
    }
    public static int Main(string[] args){
        var listener=new TcpListener(IPAddress.Loopback,0);
        try{
            listener.Start();
            var origin="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
            new Thread(()=>Serve(listener)){IsBackground=true}.Start();
            var dir=Path.GetFullPath(".work/tabs-"+Guid.NewGuid().ToString("N"));
            foreach(var engine in Engines.List().Where(x=>args.Length==0||x.key.StartsWith(args[0]))){
                Console.WriteLine(engine.key);
                string a=origin+"/a", b=origin+"/b", c=origin+"/c?q=1#test";
                var p=new Profile{engine=engine.key,id=Guid.NewGuid().ToString("N"),seed=Engines.IsFingerprint(engine.key)?123:0,
                    geo="block",network="direct",urls=a+"\n"+b};
                Visit(dir,p,x=>{Expect(x,a,b);x.location.AddTab(c);Expect(x,a,b,c);x.location.CloseTab(b);Expect(x,a,c);});
                Visit(dir,p,x=>Expect(x,a,c));
                p.restoreTabs=false;
                Visit(dir,p,x=>Expect(x,a,b));
                Console.WriteLine("PASS window close, restore and opt out");
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}finally{listener.Stop();}
    }
}
