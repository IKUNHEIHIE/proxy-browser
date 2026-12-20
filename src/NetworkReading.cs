using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Linq;
using Map=System.Collections.Generic.Dictionary<string,object>;

class NetworkReading {
    public string udp="",udpIp="",rtcMode="";
    public string v4="",v6="",dns="",rtc="",error="",time="";
    public string[] resolvers=new string[0],candidates=new string[0];
    public int lookups,requested;
    public bool localV6,rtcMismatch,dnsOverlap,clientSubnet;
    internal static IEnumerable<object> List(object input){
        return (input as IEnumerable??new object[0]).Cast<object>();
    }
    static bool Public(IPAddress ip){
        var b=ip.GetAddressBytes();
        if(b.Length==4){
            int a=b[0],c=b[1],d=b[2];
            return a!=0&&a!=10&&a!=127&&a<224&&!(a==100&&c>=64&&c<=127)&&!(a==169&&c==254)&&
                !(a==172&&c>=16&&c<=31)&&!(a==192&&(c==168||c==0&&(d==0||d==2)||c==88&&d==99))&&
                !(a==198&&(c==18||c==19||c==51&&d==100))&&!(a==203&&c==0&&d==113);
        }
        return (b[0]&0xe0)==0x20&&!(b[0]==32&&b[1]==1&&b[2]==13&&b[3]==184);
    }
    internal static string Address(string text,int family,bool publicOnly=true){
        IPAddress ip;
        if(String.IsNullOrEmpty(text)||text.Length>45||text.Contains("%")||!IPAddress.TryParse(text,out ip))return "";
        if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
        bool v4=ip.AddressFamily==AddressFamily.InterNetwork;
        if(v4&&!text.Contains(":")&&ip.ToString()!=text)return "";
        if((family!=0&&family!=(v4?4:6))||(publicOnly&&!Public(ip)))return "";
        return ip.ToString();
    }
    static string[] Interfaces(bool dns){
        try{
            return NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up)
                .Select(n=>n.GetIPProperties()).SelectMany(p=>dns?p.DnsAddresses.Cast<IPAddress>():p.UnicastAddresses.Select(a=>a.Address))
                .Select(ip=>ip.ToString()).ToArray();
        }catch{return new string[0];}
    }
    internal void Read(Map input){
        v4=Address(input["v4"] as string,4);
        v6=Address(input["v6"] as string,6);
        if(v4==""&&v6=="")error="未获取到有效公网 IP";
        localV6=v6!=""&&Interfaces(false).Contains(v6);
        var ice=input["candidates"] as Map;
        if(ice==null)return;
        var raw=List(ice["items"]).OfType<string>().ToArray();
        candidates=raw.Select(i=>Address(i,0,false)).Where(i=>i!=""&&i!="0.0.0.0"&&i!="::").Distinct().Take(32).ToArray();
        rtcMismatch=candidates.Any(ip=>ip!=v4&&ip!=v6);
        rtc="complete".Equals(ice["state"])?"complete":"unknown";
        if(rtc=="complete"&&candidates.Length==0&&raw.Any(i=>i.EndsWith(".local",StringComparison.OrdinalIgnoreCase)))rtc="mdns";
    }
    internal void Dns(Map report,int count){
        requested=count;
        lookups=Convert.ToInt32(report["lookups"]);
        resolvers=List(report["resolvers"]).OfType<Map>().Where(r=>r.ContainsKey("role")&&"resolver".Equals(r["role"]))
            .Select(r=>Address(r["ip"] as string,0)).Where(s=>s!="").Distinct().Take(48).ToArray();
        string verdict=(string)((Map)report["verdict"])["status"];
        clientSubnet=List(report["resolvers"]).OfType<Map>().Any(r=>r.ContainsKey("ecsIsClient")&&true.Equals(r["ecsIsClient"]));
        dnsOverlap=resolvers.Intersect(Interfaces(true)).Any();
        dns=resolvers.Length==0||lookups<=0?"unknown":verdict=="split"?"split":
            lookups==count&&verdict=="no_leak"&&!(report.ContainsKey("truncated")&&true.Equals(report["truncated"]))?"consistent":"unknown";
    }
}
