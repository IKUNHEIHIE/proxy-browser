using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Text;

// Chromium uses unauthenticated SOCKS. Only accept its local process tree,
// then authenticate to a separate Xray listener with a per-launch secret.
sealed class LocalGate : IDisposable {
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table,ref int bytes,bool sort,int family,int kind,int reserved);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Entry {
        public uint size,usage,pid;
        public IntPtr heap;
        public uint module,threads,parent;
        public int priority;
        public uint flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string name;
    }
    [DllImport("kernel32.dll")]static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
    [DllImport("kernel32.dll")]static extern bool Process32FirstW(IntPtr h,ref Entry e);
    [DllImport("kernel32.dll")]static extern bool Process32NextW(IntPtr h,ref Entry e);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    static int PortAt(IntPtr p,int offset){return (ushort)IPAddress.NetworkToHostOrder(Marshal.ReadInt16(p,offset));}
    internal static int Owner(int from,int to){
        int bytes=0;
        GetExtendedTcpTable(IntPtr.Zero,ref bytes,false,2,5,0);
        if(bytes<=0||bytes>64000000)return 0;
        bytes+=4096;
        var buf=Marshal.AllocHGlobal(bytes);
        try{
            if(GetExtendedTcpTable(buf,ref bytes,false,2,5,0)!=0)return 0;
            int count=Marshal.ReadInt32(buf);
            for(int i=0;i<count;i++){
                var row=IntPtr.Add(buf,4+24*i);
                if(Marshal.ReadInt32(row)==5&&PortAt(row,8)==from&&PortAt(row,16)==to&&
                   Marshal.ReadInt32(row,4)==0x0100007f&&Marshal.ReadInt32(row,12)==0x0100007f)
                    return Marshal.ReadInt32(row,20);
            }
            return 0;
        }finally{Marshal.FreeHGlobal(buf);}
    }
    volatile Process allowed;
    readonly Process xray;
    readonly int backend;
    readonly byte[] auth;
    internal static byte[] Credentials(string password){
        var user=Encoding.ASCII.GetBytes("islet");
        var pass=Encoding.ASCII.GetBytes(password);
        var data=new byte[3+user.Length+pass.Length];
        data[0]=1;data[1]=(byte)user.Length;
        user.CopyTo(data,2);
        data[2+user.Length]=(byte)pass.Length;
        pass.CopyTo(data,3+user.Length);
        return data;
    }
    readonly TcpListener listener=new TcpListener(IPAddress.Loopback,0);
    public readonly int port;
    public void Bind(Process p){allowed=p;}
    bool Permitted(int pid){
        var root=allowed;
        if(pid<=0||root==null||root.HasExited)return false;
        if(root.Id==pid)return true;
        // Chromium network service is a direct child running the same executable.
        var h=CreateToolhelp32Snapshot(2,0);
        if(h==new IntPtr(-1))return false;
        try{
            var e=new Entry{size=(uint)Marshal.SizeOf(typeof(Entry))};
            if(Process32FirstW(h,ref e))do{
                if(e.pid==pid)return e.parent==root.Id&&String.Equals(e.name,root.ProcessName+".exe",StringComparison.OrdinalIgnoreCase)&&!root.HasExited;
            }while(Process32NextW(h,ref e));
            return false;
        }finally{CloseHandle(h);}
    }
    readonly UdpLink udp;
    public LocalGate(Process proc,int target,string pass,UdpLink link=null){
        udp=link;
        xray=proc;backend=target;
        auth=Credentials(pass);
        listener.ExclusiveAddressUse=true;
        listener.Start();
        port=((IPEndPoint)listener.LocalEndpoint).Port;
        Accept();
    }
    volatile bool closed;
    async void Accept(){
        while(!closed){
            try{var c=await listener.AcceptTcpClientAsync().ConfigureAwait(false);Dispatch(c);continue;}
            catch{}
            if(!closed)await Task.Delay(100).ConfigureAwait(false);
        }
    }
    void Dispatch(TcpClient c){Task.Run(()=>Serve(c));}
    async Task Serve(TcpClient c){
        using(c)using(var upstream=new TcpClient()){
            try{
                int from=((IPEndPoint)c.Client.RemoteEndPoint).Port;
                bool ok=false;
                for(int n=0;n<4&&!closed&&!xray.HasExited;n++){
                    if(Permitted(Owner(from,port))){ok=true;break;}
                    await Task.Delay(30).ConfigureAwait(false);
                }
                if(!ok||closed)return;
                c.NoDelay=upstream.NoDelay=true;
                c.ReceiveTimeout=upstream.ReceiveTimeout=3000;
                var a=c.GetStream();
                if(a.ReadByte()!=5)return;
                int count=a.ReadByte();bool plain=false;
                for(int i=0;i<count;i++)if(a.ReadByte()==0)plain=true;
                if(!plain||closed||xray.HasExited)return;
                await upstream.ConnectAsync(IPAddress.Loopback,backend).ConfigureAwait(false);
                if(xray.HasExited||closed)return;
                var b=upstream.GetStream();
                b.Write(new byte[]{5,1,2},0,3);
                if(b.ReadByte()!=5||b.ReadByte()!=2)return;
                b.Write(auth,0,auth.Length);
                if(b.ReadByte()!=1||b.ReadByte()!=0)return;
                a.Write(new byte[]{5,0},0,2);
                if(udp!=null&&udp.turn!=""&&UdpLink.IsTurn(a,b)){
                    upstream.Close();
                    await udp.Serve(c,xray).ConfigureAwait(false);
                    return;
                }
                var send=a.CopyToAsync(b,16384);
                var receive=b.CopyToAsync(a,16384);
                await Task.WhenAny(send,receive).ConfigureAwait(false);
                c.Close();upstream.Close();
                await Task.WhenAll(send,receive).ConfigureAwait(false);
            }catch{} // Fail closed on peer shutdown, PID lookup or handshake failure.
        }
    }
    public void Dispose(){closed=true;listener.Stop();}
}
