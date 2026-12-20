using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Collections.Generic;

[assembly: AssemblyTitle("Proxy Browser")]
[assembly: AssemblyProduct("Proxy Browser")]
[assembly: AssemblyDescription("Proxy Browser")]
[assembly: AssemblyVersion("0.21.0.0")]
[assembly: AssemblyFileVersion("0.21.0.0")]

partial class App {
    static Workspace ws;
    static string address,token=Guid.NewGuid().ToString("N");
    static readonly string styleNonce=Guid.NewGuid().ToString("N");
    static TcpListener listener;
    static readonly Dictionary<string,byte[]> assets=new Dictionary<string,byte[]>();
    static byte[] Asset(string name){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}
    }
    static void Reply(NetworkStream s,string type,byte[] bytes,int code=200){
        string header="HTTP/1.1 "+code+(code==200?" OK":" Error")+"\r\nContent-Length: "+bytes.Length+
            "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n"+
            "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self' 'nonce-"+styleNonce+"'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\nContent-Type: "+type+"; charset=utf-8\r\n\r\n";
        var head=Encoding.ASCII.GetBytes(header);s.Write(head,0,head.Length);s.Write(bytes,0,bytes.Length);
    }
    static void Handle(TcpClient client){
        using(client)try{
            client.ReceiveTimeout=5000;client.SendTimeout=8000;
            var s=client.GetStream();
            var header=new StringBuilder();
            while(header.Length<16384){
                int c=s.ReadByte();if(c<0)return;header.Append((char)c);
                int n=header.Length;
                if(n>=4&&c==10&&header[n-2]==13&&header[n-3]==10&&header[n-4]==13)break;
            }
            if(header.Length>=16384)return;
            var lines=header.ToString().Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries);
            var h=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var l in lines.Skip(1)){int i=l.IndexOf(':');if(i>0)h.Add(l.Substring(0,i),l.Substring(i+1).Trim());}
            if(h["Host"]!=address)return;
            var parts=lines[0].Split(' ');
            if(parts[0]=="GET"&&assets.ContainsKey(parts[1])){
                Reply(s,parts[1]=="/favicon.ico"?"image/x-icon":parts[1]=="/"?"text/html":parts[1].EndsWith(".js")?"application/javascript":"text/css",assets[parts[1]]);
                return;
            }
            if(parts[0]!="POST"||parts[1]!="/rpc"||!h.ContainsKey("Origin")||h["Origin"]!="http://"+address||
                !h.ContainsKey("X-Islet")||h["X-Islet"]!=token || h.ContainsKey("Transfer-Encoding")){
                Reply(s,"text/plain",new byte[0],403);return;
            }
            int length=Int32.Parse(h["Content-Length"]);
            if(length<1||length>3000000){Reply(s,"text/plain",new byte[0],413);return;}
            var body=new byte[length];
            for(int pos=0;pos<length;){int n=s.Read(body,pos,length-pos);if(n<=0)return;pos+=n;}
            string result;
            try{result=ws.Dispatch(Encoding.UTF8.GetString(body));}
            catch(Exception e){
                var message=e.GetType()==typeof(Exception)?e.Message:"操作失败，请检查配置、磁盘空间及程序权限。";
                result=new JavaScriptSerializer().Serialize(new{error=message});
            }
            Reply(s,"application/json",Encoding.UTF8.GetBytes(result));
        }catch{}
    }
    static void Listen(){
        try{
            while(true){
                TcpClient c=listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(_=>Handle(c));
            }
        }catch(SocketException){}catch(ObjectDisposedException){}
    }
    static void LoadUI(){
        assets["/"]=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Asset("index.html")).Replace("__STYLE_NONCE__",styleNonce));
        assets["/favicon.ico"]=Asset("proxy-browser.ico");
        assets["/app.js"]=Asset("app.js");
        assets["/style.css"]=Asset("style.css");
    }
    static Process Show(){
        var host=Browser.Paths.Values.FirstOrDefault(File.Exists);
        if(host==null){
            var available=Engines.List().FirstOrDefault(c=>!Engines.IsFingerprint(c.key));
            if(available==null)throw new Exception("未找到可用浏览器。首次运行需安装 Chrome 或 Edge。");
            host=Engines.PathFor(available.key);
        }
        var args=Browser.Common(Path.Combine(ws.root,"console"))+" --window-size=1280,820 --no-proxy-server --disable-save-password-bubble --app=http://"+address+"/#"+token;
        return Process.Start(new ProcessStartInfo(host,args){UseShellExecute=false});
    }
    [STAThread]
    public static void Main(){
        bool owner;
        using(var gate=new Mutex(true,@"Local\IsletWorkspace_v1",out owner))
        using(var again=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\IsletShow_v1")){
            if(!owner){
                EventWaitHandle current;
                if(EventWaitHandle.TryOpenExisting(@"Local\ProxyBrowserReady_v18",out current)){
                    current.Dispose();again.Set();return;
                }
                while(!owner){
                    if(MessageBox.Show("旧版程序仍在使用此工作区。请先保存内容，关闭旧版工作台及其环境后重试。","Proxy Browser 0.21",MessageBoxButtons.RetryCancel)!=DialogResult.Retry)return;
                    try{owner=gate.WaitOne(1500);}catch(AbandonedMutexException){owner=true;}
                }
            }
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\ProxyBrowserReady_v18"))
            try{
                Core.Inspect();
                ws=new Workspace(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IsletBrowser"));
                ws.WarnChange=message=>new Thread(()=>{
                    try{
                        MessageBox.Show(message,"Proxy Browser · 出口 IP 变动",MessageBoxButtons.OK,MessageBoxIcon.Warning,
                            MessageBoxDefaultButton.Button1,MessageBoxOptions.DefaultDesktopOnly);
                    }catch(InvalidOperationException){} // The workbench retains the alert if the desktop is locked.
                }){IsBackground=true}.Start();
                File.WriteAllBytes(Path.Combine(ws.root,"inspect.html"),Asset("inspect.html"));
                LoadUI();
                listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
                address="127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
                new Thread(Listen){IsBackground=true}.Start();
                Application.EnableVisualStyles();
                using(var tray=new BrowserTray(ws,again,Show,Asset("proxy-browser.ico"))){
                    tray.Start();
                    Application.Run(tray);
                }
            }catch(Exception ex){MessageBox.Show(ex.Message,"Proxy Browser · 启动失败");}
            finally{if(listener!=null)listener.Stop();gate.ReleaseMutex();}
        }
    }
}
