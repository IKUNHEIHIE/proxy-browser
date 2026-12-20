using System;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

static class UdpProbe {
    internal static byte[] Request(){
        var bytes=new byte[20];
        using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
        new byte[]{0,1,0,0,0x21,0x12,0xa4,0x42}.CopyTo(bytes,0);
        return bytes;
    }
    static int Word(byte[] data,int offset){return data[offset]*256+data[offset+1];}
    internal static string Address(byte[] packet,byte[] request){
        if(packet.Length<20||packet.Length>2048||packet.Length%4!=0||Word(packet,0)!=0x0101||
            Word(packet,2)!=packet.Length-20)return "";
        for(int i=4;i<20;i++)if(packet[i]!=request[i])return "";
        string address="";
        for(int i=20;i<packet.Length;){
            int type=Word(packet,i),length=Word(packet,i+2);
            i+=4;
            if(length>packet.Length-i)return "";
            if(type==0x20){
                if(length<4||address!="")return "";
                int family=packet[i+1],size=family==1?4:family==2?16:0;
                if(size==0||length!=size+4||(Word(packet,i+2)^0x2112)==0)return "";
                var ip=new byte[size];
                for(int j=0;j<size;j++)ip[j]=(byte)(packet[i+4+j]^request[4+j]);
                address=NetworkReading.Address(new IPAddress(ip).ToString(),0);
                if(address=="")return "";
            }
            i+=(length+3)&~3;
        }
        return address;
    }
    public static void Measure(Func<TcpClient> open,NetworkReading reading,Func<bool> current){
        reading.udp="unknown";reading.udpIp="";
        try{
            if(!current())return;
            using(var client=open()){
                if(client==null){reading.udp="unsupported";return;}
                var stream=client.GetStream();
                var request=Request();
                UdpLink.Send(stream,request);
                var ip=Address(UdpLink.Receive(stream),request);
                if(ip==""||!current())return;
                reading.udpIp=ip;
                string exit=ip.Contains(":")?reading.v6:reading.v4;
                reading.udp=exit==""?"observed":exit==ip?"same":"different";
            }
        }catch{reading.udp="unknown";}
    }
}
