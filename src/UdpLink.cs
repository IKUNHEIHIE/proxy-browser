using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using System.Threading;

// Xray's authenticated loopback VLESS inbound carries datagrams over a per-flow
// TCP connection. No UDP listener, system routes or direct Internet sockets.
sealed class UdpLink {
    readonly string id=Guid.NewGuid().ToString("N");
    readonly int port;
    public readonly string turn;
    long sent,received;
    public object Counters(){
        return new{sent=Interlocked.Read(ref sent),received=Interlocked.Read(ref received)};
    }
    public UdpLink(int occupied,string target){
        turn=target??"";
        do{
            var socket=new TcpListener(IPAddress.Loopback,0);
            socket.Start();
            port=((IPEndPoint)socket.LocalEndpoint).Port;
            socket.Stop();
        }while(port==occupied);
    }
    public object Inbound(){
        return new{listen="127.0.0.1",port,protocol="vless",settings=new{
            clients=new[]{new{id=Guid.Parse(id).ToString("D")}},decryption="none"}};
    }
    public TcpClient Open(Process core,bool probe){
        if(!probe&&turn=="")throw new InvalidOperationException();
        var client=new TcpClient{NoDelay=true,ReceiveTimeout=3500,SendTimeout=3500};
        try{
            client.Connect(IPAddress.Loopback,port);
            if(core.HasExited||LocalGate.Owner(port,((IPEndPoint)client.Client.LocalEndPoint).Port)!=core.Id)
                throw new IOException();
            using(var bytes=new MemoryStream()){
                bytes.WriteByte(0);
                for(int i=0;i<32;i+=2)bytes.WriteByte(Convert.ToByte(id.Substring(i,2),16));
                bytes.WriteByte(0);
                bytes.WriteByte(2); // UDP
                int remote=probe?19302:3478;
                bytes.WriteByte((byte)(remote>>8));bytes.WriteByte((byte)remote);
                var address=probe?Encoding.ASCII.GetBytes("stun.l.google.com"):IPAddress.Parse(turn).GetAddressBytes();
                bytes.WriteByte((byte)(probe?2:1));
                if(probe)bytes.WriteByte((byte)address.Length);
                bytes.Write(address,0,address.Length);
                bytes.WriteTo(client.GetStream());
            }
            return client;
        }catch{client.Close();throw;}
    }
    internal static void Send(Stream stream,byte[] data){
        stream.WriteByte((byte)(data.Length>>8));stream.WriteByte((byte)data.Length);
        stream.Write(data,0,data.Length);
    }
    internal static byte[] Receive(Stream stream){
        var reader=new BinaryReader(stream);
        if(reader.ReadByte()!=0||reader.ReadByte()!=0)throw new InvalidDataException();
        int length=reader.ReadByte()*256+reader.ReadByte();
        if(length>2048)throw new InvalidDataException();
        var bytes=reader.ReadBytes(length);
        if(bytes.Length!=length)throw new EndOfStreamException();
        return bytes;
    }
    // Parse only the CONNECT header. Replay every ordinary request verbatim.
    internal static bool IsTurn(NetworkStream input,NetworkStream normal){
        var r=new BinaryReader(input);
        var header=r.ReadBytes(4);
        if(header.Length!=4||header[0]!=5||header[1]!=1||header[2]!=0)throw new InvalidDataException();
        int family=header[3],n=family==1?4:family==4?16:family==3?r.ReadByte():0;
        if(n==0)throw new InvalidDataException();
        var dest=r.ReadBytes(n+2);
        if(dest.Length!=n+2)throw new EndOfStreamException();
        string host=family==3?Encoding.ASCII.GetString(dest,0,n):family==1?
            new IPAddress(new byte[]{dest[0],dest[1],dest[2],dest[3]}).ToString():"";
        if(host=="192.0.2.1"&&dest[n]*256+dest[n+1]==3478)return true;
        normal.Write(header,0,4);
        if(family==3)normal.WriteByte((byte)n);
        normal.Write(dest,0,dest.Length);
        return false;
    }
    static async Task Read(Stream source,byte[] bytes,int offset,int length){
        while(length>0){
            int n=await source.ReadAsync(bytes,offset,length).ConfigureAwait(false);
            if(n==0)throw new EndOfStreamException();
            offset+=n;length-=n;
        }
    }
    // TURN TCP framing (RFC 8656): STUN messages have a 20-byte header,
    // ChannelData a 4-byte header and padding on streams only.
    internal static int Size(byte[] buffer){
        int length=buffer[2]*256+buffer[3];
        if(buffer[0]<64&&length%4==0)return length+20;
        if(buffer[0]>=64&&buffer[0]<128)return length+4;
        throw new InvalidDataException();
    }
    static void Validate(byte[] data,int size){
        if(Size(data)!=size||size>65507)throw new InvalidDataException();
        if(data[0]<64&&(data[4]!=0x21||data[5]!=0x12||data[6]!=0xa4||data[7]!=0x42))
            throw new InvalidDataException();
    }
    internal async Task Upload(Stream local,Stream remote){
        var frame=new byte[65536];
        bool first=true;
        while(true){
            await Read(local,frame,0,4).ConfigureAwait(false);
            int size=Size(frame);
            if(size>65507||(first&&(frame[0]!=0||frame[1]!=3)))throw new InvalidDataException();
            await Read(local,frame,4,((size+3)&~3)-4).ConfigureAwait(false);
            Validate(frame,size);
            first=false;
            var count=new byte[]{(byte)(size>>8),(byte)size};
            await remote.WriteAsync(count,0,2).ConfigureAwait(false);
            await remote.WriteAsync(frame,0,size).ConfigureAwait(false);
            Interlocked.Increment(ref sent);
        }
    }
    internal async Task Download(Stream remote,Stream local){
        var frame=new byte[65536];
        await Read(remote,frame,0,2).ConfigureAwait(false);
        if(frame[0]!=0||frame[1]!=0)throw new InvalidDataException();
        while(true){
            await Read(remote,frame,0,2).ConfigureAwait(false);
            int size=frame[0]*256+frame[1];
            if(size<4||size>65507)throw new InvalidDataException();
            await Read(remote,frame,0,size).ConfigureAwait(false);
            int length=Size(frame),padded=(length+3)&~3;
            if(padded>65508||(size!=length&&size!=padded))throw new InvalidDataException();
            Validate(frame,length);
            Array.Clear(frame,length,padded-length);
            await local.WriteAsync(frame,0,padded).ConfigureAwait(false);
            Interlocked.Increment(ref received);
        }
    }
    public async Task Serve(TcpClient browser,Process core){
        using(var channel=Open(core,false)){
            var local=browser.GetStream();
            local.Write(new byte[]{5,0,0,1,127,0,0,1,0,0},0,10);
            var up=Upload(local,channel.GetStream());
            var down=Download(channel.GetStream(),local);
            await Task.WhenAny(up,down).ConfigureAwait(false);
            browser.Close();channel.Close();
            await Task.WhenAll(up,down).ConfigureAwait(false);
        }
    }
}
