using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Security.Cryptography;

class Privacy19 {
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static byte[] Reply(byte[] request){
        var reply=request.Concat(new byte[]{0,32,0,8,0,1,3,8,0,0,0,0}).ToArray();
        reply[0]=1;reply[3]=12;
        for(int i=0;i<4;i++)reply[28+i]=(byte)(request[4+i]^8);
        return reply;
    }
    // A loopback SOCKS5 server with UDP ASSOCIATE. It never contacts the
    // requested address. Return either a synthetic STUN or TURN response.
    sealed class SocksFixture : IDisposable {
        readonly TcpListener server=new TcpListener(IPAddress.Loopback,0);
        public string Link {get{return "socks5://"+server.LocalEndpoint;}}
        public volatile bool seen;
        public SocksFixture(bool turn){
            server.Start();
            new Thread(()=>{
                try{
                    while(!seen)using(var control=server.AcceptTcpClient())
                    using(var udp=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
                        control.ReceiveTimeout=6500;
                        var s=control.GetStream();var r=new BinaryReader(s);
                        if(r.ReadByte()!=5)return;
                        r.ReadBytes(r.ReadByte());
                        s.Write(new byte[]{5,0},0,2);
                        if(r.ReadByte()!=5||r.ReadByte()!=3||r.ReadByte()!=0)continue;
                        int type=r.ReadByte();
                        r.ReadBytes((type==3?r.ReadByte():type==1?4:16)+2);
                        int port=((IPEndPoint)udp.Client.LocalEndPoint).Port;
                        s.Write(new byte[]{5,0,0,1,127,0,0,1,(byte)(port>>8),(byte)port},0,10);
                        udp.Client.ReceiveTimeout=6000;
                        IPEndPoint from=null;
                        byte[] packet=udp.Receive(ref from);
                        int end=packet[3]==3?packet[4]+5:8;
                        int remote=packet[end]*256+packet[end+1];
                        if(!IPAddress.IsLoopback(from.Address)||remote!=(turn?3478:19302))return;
                        var msg=packet.Skip(end+2).ToArray();
                        if(msg[0]!=0||msg[1]!=(turn?3:1))return;
                        var reply=Reply(msg.Take(20).ToArray());
                        if(turn){
                            if(!packet.Skip(4).Take(4).SequenceEqual(new byte[]{9,9,9,9}))return;
                            var challenge=msg.Take(20).Concat(new byte[]{0,9,0,4,0,0,4,1,
                                0,20,0,4,116,101,115,116,0,21,0,4,49,50,51,52}).ToArray();
                            challenge[0]=1;challenge[1]=0x13;challenge[3]=24;
                            var first=packet.Take(end+2).Concat(challenge).ToArray();
                            udp.Send(first,first.Length,from);
                            var retry=udp.Receive(ref from).Skip(end+2).Take(20).ToArray();
                            reply=Reply(retry);
                            reply[1]=3;reply[3]=56;
                            reply=reply.Concat(new byte[]{0,22,0,8,0,1,3,9,0x25,0x16,0xa0,0x46,0,13,0,4,0,0,2,88}).ToArray();
                            // RFC TURN long-term authentication, fixed loopback fixture credentials.
                            using(var md5=MD5.Create())
                            using(var hmac=new HMACSHA1(md5.ComputeHash(Encoding.ASCII.GetBytes("test:test:test"))))
                                reply=reply.Concat(new byte[]{0,8,0,20}).Concat(hmac.ComputeHash(reply)).ToArray();
                        }
                        var answer=packet.Take(end+2).Concat(reply).ToArray();
                        seen=true;
                        udp.Send(answer,answer.Length,from);
                        Thread.Sleep(750);
                    }
                }catch(IOException){}catch(SocketException){}catch(ObjectDisposedException){}
            }){IsBackground=true}.Start();
        }
        public void Dispose(){server.Stop();}
    }
    static void Udp(){
        var dir=Path.GetFullPath(".work/privacy19-reload-"+Guid.NewGuid().ToString("N"));
        var workspace=new Workspace(dir);
        workspace.Dispatch("{\"op\":\"add\",\"items\":[{\"name\":\"privacy19\",\"canvasFrames\":true,\"rtcPolicy\":\"off\"}]}");
        var reloaded=new Workspace(dir).data.profiles.Single();
        Check(reloaded.canvasFrames&&reloaded.rtcPolicy=="off"&&reloaded.restrictRtc,"persisted policies after workspace restart");
        var broken=new Profile{rtcPolicy="udp",turnIp="127.0.0.1",proxy="x"};
        bool rejected=false;
        try{broken.CheckRoute();}catch{rejected=true;}
        Check(rejected,"reject loopback TURN");
        var native=new Profile{restrictRtc=false};
        var allowed=new Profile{canvasFrames=true,canvasAllow=" Editor.example.com\neditor.example.com "};
        Check(PrivacyPolicy.Script(allowed).Contains("[\"https://editor.example.com\"]"),"trusted HTTPS origin canonical and unique");
        allowed.canvasAllow="*.example.com";rejected=false;
        try{PrivacyPolicy.Script(allowed);}catch{rejected=true;}
        Check(rejected,"reject wildcard canvas exception");
        Check(!Browser.Arguments(native,"test",null).Contains("webrtc-ip-handling"),"native opt-out");
        Check(Browser.Arguments(new Profile(),"test",null).Contains("disable_non_proxied_udp"),"default restricts non-proxied UDP");
        var link=new UdpLink(-1,"9.9.9.9");
        var allocate=UdpProbe.Request();allocate[1]=3;
        var data=new byte[]{64,1,0,3,7,8,9};
        var wire=allocate.Concat(data).Concat(new byte[]{0}).ToArray();
        var buffer=new MemoryStream();
        try{link.Upload(new MemoryStream(wire),buffer).GetAwaiter().GetResult();}catch(EndOfStreamException){}
        Check(buffer.ToArray().SequenceEqual(new byte[]{0,20}.Concat(allocate).Concat(new byte[]{0,7}).Concat(data)),"TURN channels strip TCP padding");
        var received=new MemoryStream();
        try{link.Download(new MemoryStream(new byte[]{0,0}.Concat(buffer.ToArray()).ToArray()),received).GetAwaiter().GetResult();}catch(EndOfStreamException){}
        Check(received.ToArray().SequenceEqual(wire),"TURN channels restore TCP padding");
        var req=UdpProbe.Request();
        var good=Reply(req);
        Check(UdpProbe.Address(good,req)=="8.8.8.8","STUN mapped address");
        Check(UdpProbe.Address(good,UdpProbe.Request())==""&&UdpProbe.Address(good.Take(28).ToArray(),req)=="","wrong nonce and truncation");
        var r=new NetworkReading{v4="8.8.8.8"};
        using(var http=new Core(new Route("http://127.0.0.1:1"),true))
            UdpProbe.Measure(http.ProbeChannel,r,()=>true);
        Check(r.udp=="unsupported","HTTP cannot pass UDP probe");
        using(var server=new SocksFixture(false))
        using(var core=new Core(new Route(server.Link),true)){
            UdpProbe.Measure(core.ProbeChannel,r,()=>true);
            Check(server.seen&&r.udp=="same"&&r.udpIp=="8.8.8.8","Xray UDP loopback roundtrip "+r.udp+" seen="+server.seen);
            r=new NetworkReading();
            UdpProbe.Measure(core.ProbeChannel,r,()=>true);
            Check(r.udp=="unknown"&&r.udpIp=="","no response is inconclusive");
        }
    }
    const string Frame=@"<!doctype html><script>
      function sample(){
        let pixel='ok',rtc='off';
        try{const c=document.createElement('canvas');c.getContext('2d').getImageData(0,0,1,1);c.toDataURL()}catch(e){pixel=e.name}
        if(typeof RTCPeerConnection==='function'){
          const pc=new RTCPeerConnection();
          pc.setConfiguration({iceTransportPolicy:'all'});
          rtc=pc.getConfiguration().iceTransportPolicy;
          pc.close();
        }
        return pixel+'-'+rtc;
      }
      if(self!==top)parent.postMessage(sample(),'*');
    </script>";
    static void Serve(TcpListener listener,int port){
        try{
            while(true){
                var client=listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(_=>{
                    using(client)try{
                        client.ReceiveTimeout=3000;
                        var stream=client.GetStream();
                        var reader=new StreamReader(stream,Encoding.ASCII);
                        var line=reader.ReadLine();
                        while(!String.IsNullOrEmpty(reader.ReadLine())){}
                        var body=Frame;
                        if(line!=null&&line.StartsWith("GET /test "))body+=@"<body><script>
                          const main=sample(),same=document.createElement('iframe'),cross=document.createElement('iframe');
                          let a='',b='';
                          onmessage=e=>{
                            if(e.source===same.contentWindow)a=e.data;
                            if(e.source===cross.contentWindow)b=e.data;
                            if(a&&b)document.title='Result|'+main+'|'+a+'|'+b+'|END'
                          };
                          same.src='/frame';cross.src='http://localhost:"+port+@"/frame';
                          document.body.append(same,cross);
                        </script>";
                        var output=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nConnection: close\r\n\r\n"+body);
                        stream.Write(output,0,output.Length);
                    }catch(IOException){}
                });
            }
        }catch(SocketException){}catch(ObjectDisposedException){}
    }
    static void Desktop(string dir,string engine,int port,string policy,bool frames){
        var p=new Profile{id=Guid.NewGuid().ToString("N"),engine=engine,rtcPolicy=policy,canvasFrames=frames,
            geo="block",seed=Engines.IsFingerprint(engine)?1234:0,network="direct"};
        var expected=policy==""?"all":policy;
        var prefix="Result|ok-"+expected+"|ok-"+expected+"|"+(frames?"SecurityError":"ok")+"-"+expected+"|END";
        using(var b=new Browser(p,null,dir,"http://127.0.0.1:"+port+"/test")){
            try{
                string title="";
                for(int i=0;i<85&&b.Alive;i++){
                    Thread.Sleep(120);b.proc.Refresh();title=b.proc.MainWindowTitle;
                    if(title.StartsWith("Result|"))break;
                }
                Check(title.StartsWith(prefix),engine+" "+policy+" "+title);
            }finally{
                if(b.Alive)b.Close();
                Check(b.proc.WaitForExit(6000),"closed");
            }
        }
    }
    static void TestTurn(string root,string engine){
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        var seen=new ManualResetEventSlim();
        var allocated=new ManualResetEventSlim();
        var thread=new Thread(()=>{
            try{
                while(true){
                    var client=listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_=>{
                        using(client)try{
                            client.ReceiveTimeout=4000;
                            var stream=client.GetStream();
                            var br=new BinaryReader(stream);
                            if(br.ReadByte()!=5)return;
                            br.ReadBytes(br.ReadByte());
                            stream.Write(new byte[]{5,0},0,2);
                            if(br.ReadByte()!=5||br.ReadByte()!=1||br.ReadByte()!=0)return;
                            int family=br.ReadByte();
                            var host=br.ReadBytes(family==3?br.ReadByte():family==1?4:16);
                            if(br.ReadByte()*256+br.ReadByte()!=3478)return;
                            seen.Set();
                            stream.Write(new byte[]{5,0,0,1,127,0,0,1,4,0},0,10);
                            var header=br.ReadBytes(20);
                            if(header.Length!=20||header[0]!=0||header[1]!=3)return;
                            var body=br.ReadBytes(header[2]*256+header[3]);
                            for(int i=0;i+8<=body.Length;){
                                if(body[i]==0&&body[i+1]==25&&body[i+4]==17)allocated.Set();
                                i+=4+((body[i+2]*256+body[i+3]+3)&~3);
                            }
                        }catch(IOException){}
                    });
                }
            }catch(SocketException){}catch(ObjectDisposedException){}
        }){IsBackground=true};
        thread.Start();
        try{
            Directory.CreateDirectory(root);
            var path=Path.Combine(root,"turn.html");
            File.WriteAllText(path,@"<!doctype html><script>
              const pc=new RTCPeerConnection({iceServers:[{urls:'turn:192.0.2.1:3478?transport=tcp',username:'test',credential:'test'}]});
              pc.createDataChannel('test');pc.createOffer().then(o=>pc.setLocalDescription(o));
              pc.onicecandidateerror=e=>document.title='turn error '+e.errorCode+' '+e.errorText;
              document.title='turn '+pc.getConfiguration().iceTransportPolicy;
            </script>");
            var n=new Node{id="local",secret=Node.Protect("socks5://"+listener.LocalEndpoint)};
            var p=new Profile{id=Guid.NewGuid().ToString("N"),engine=engine,proxy=n.id,canvasFrames=true,seed=engine=="Chrome"?0:123};
            using(var b=new Browser(p,n,root,new Uri(path).AbsoluteUri)){
                try{
                    bool ok=allocated.Wait(7000);
                    b.proc.Refresh();
                    Check(ok,engine+" TURN requested UDP relay via Xray TCP, CONNECT="+seen.IsSet+" "+b.proc.MainWindowTitle);
                }finally{if(b.Alive)b.Close();b.proc.WaitForExit(6000);}
            }
        }finally{listener.Stop();}
    }
    static void TestBridge(string root,string engine){
        Directory.CreateDirectory(root);
        var path=Path.Combine(root,"turn-udp.html");
        File.WriteAllText(path,@"<!doctype html><script>
          const other=new RTCPeerConnection({iceServers:[
            {urls:'turn:8.8.8.8:3478?transport=udp',username:'other',credential:'other'},
            {urls:'turns:9.9.9.9:3478?transport=tcp',username:'tls',credential:'tls'}]});
          if(other.getConfiguration().iceServers.length!==0)throw Error('mismatched TURN accepted');
          other.close();
          const pc=new RTCPeerConnection({iceServers:[{urls:'turn:9.9.9.9:3478?transport=udp',username:'test',credential:'test'}]});
          pc.createDataChannel('test');
          pc.onicecandidate=e=>{if(e.candidate?.type==='relay')document.title='UDP-OK-'+e.candidate.address};
          pc.onicecandidateerror=e=>document.title='turn error '+e.errorCode+' '+e.errorText;
          pc.createOffer().then(o=>pc.setLocalDescription(o));document.title='turn '+pc.getConfiguration().iceTransportPolicy;
        </script>");
        using(var server=new SocksFixture(true)){
            var n=new Node{id="local",secret=Node.Protect(server.Link)};
            var p=new Profile{id=Guid.NewGuid().ToString("N"),engine=engine,proxy=n.id,rtcPolicy="udp",turnIp="9.9.9.9",seed=engine=="Chrome"?0:123};
            using(var b=new Browser(p,n,root,new Uri(path).AbsoluteUri)){
                try{
                    string title="";
                    for(int i=0;i<75&&b.Alive;i++){
                        Thread.Sleep(100);b.proc.Refresh();title=b.proc.MainWindowTitle;
                        if(title.StartsWith("UDP-OK-"))break;
                    }
                    Check(server.seen&&title.StartsWith("UDP-OK-4.4.4.4"),engine+" TURN UDP via Xray, received="+server.seen+" "+title);
                    var json=new System.Web.Script.Serialization.JavaScriptSerializer();
                    var counters=json.Deserialize<System.Collections.Generic.Dictionary<string,long>>(json.Serialize(b.core.TurnCounters()));
                    Check(counters["sent"]>=2&&counters["received"]>=2,"TURN bridge live counters");
                }finally{if(b.Alive)b.Close();b.proc.WaitForExit(6000);}
            }
        }
    }
    static int Main(string[] args){
        try{
            if(args.Contains("--turn")){
                foreach(var key in new[]{Engines.FpKey,"Chrome"}){
                    TestTurn(Path.GetFullPath(".work/turn-"+Guid.NewGuid().ToString("N")),key);
                    TestBridge(Path.GetFullPath(".work/turn-"+Guid.NewGuid().ToString("N")),key);
                }
                return 0;
            }
            if(!args.Contains("--browser"))Udp();
            if(args.Contains("--udp"))return 0;
            var root=Path.GetFullPath(".work/privacy19-"+Guid.NewGuid().ToString("N"));
            var server=new TcpListener(IPAddress.Loopback,0);
            server.Start();
            try{
                int port=((IPEndPoint)server.LocalEndpoint).Port;
                new Thread(()=>Serve(server,port)){IsBackground=true}.Start();
                foreach(var key in Engines.List().Select(e=>e.key).Where(k=>k==Engines.FpKey||k=="Chrome")){
                    Desktop(root,key,port,"",false);
                    Desktop(root,key,port,"off",true);
                    Desktop(root,key,port,"relay",true);
                }
            }finally{server.Stop();}
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
