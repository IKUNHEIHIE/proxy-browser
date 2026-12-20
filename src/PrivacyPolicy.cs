using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

static class PrivacyPolicy {
    public static string Rtc(Profile f){
        if(f.rtcPolicy!="")return f.rtcPolicy;
        return f.restrictRtc||!String.IsNullOrEmpty(f.proxy)?"tcp":"native";
    }
    public static string Canvas(Profile f){
        return f.blockCanvas?"block":f.canvasFrames?"frames":
            f.engine==Engines.FpKey&&f.varyCanvas?"noise":"native";
    }
    public static bool NeedsPage(Profile f){return f.canvasFrames||f.rtcPolicy!=""||f.portGuard;}
    public static void Check(Profile f){
        if(f.rtcPolicy!=""&&f.rtcPolicy!="off"&&f.rtcPolicy!="relay"&&f.rtcPolicy!="udp")
            throw new Exception("未知的 WebRTC 策略。");
        if(f.rtcPolicy=="udp"){
            if(String.IsNullOrEmpty(f.proxy)||String.IsNullOrEmpty(f.turnIp)||NetworkReading.Address(f.turnIp,4)!=f.turnIp)
                throw new Exception("代理 UDP 需要绑定节点并指定 TURN 服务的公网 IPv4 地址。");
        }else if(!String.IsNullOrEmpty(f.turnIp))throw new Exception("仅代理 UDP 模式可指定 TURN 服务。");
        if(f.rtcPolicy!=""&&!f.restrictRtc)throw new Exception("所选 WebRTC 策略需要限制非代理 UDP。");
        if(f.probeUdp&&(String.IsNullOrEmpty(f.proxy)||!f.restrictRtc||f.rtcPolicy=="off"))
            throw new Exception("UDP 探测需要绑定代理、限制非代理 UDP 并允许 WebRTC。");
        if(f.canvasFrames&&(f.blockCanvas||f.varyCanvas))
            throw new Exception("跨源画布保护不能同时启用扰动或全局禁止读取。");
        if(f.canvasAllow!=""&&!f.canvasFrames)throw new Exception("仅平衡模式支持画布例外。");
        Origins(f.canvasAllow);
    }
    static string[] Origins(string text){
        if(text==null||text.Length>2048)throw new Exception("画布例外最多 2048 个字符。");
        var hosts=text.Split('\n').Select(x=>x.Trim().ToLowerInvariant()).Where(x=>x!="").Distinct().ToArray();
        if(hosts.Length>20||hosts.Any(host=>host.Length>253||
            !Regex.IsMatch(host,@"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}\z")))
            throw new Exception("画布例外最多 20 个完整域名，每行一个，不含协议、端口或路径。");
        return hosts.Select(x=>"https://"+x).ToArray();
    }
    public static string Script(Profile f){
        Check(f);
        var rtc=f.rtcPolicy=="off"?Off:f.rtcPolicy=="relay"||f.rtcPolicy=="udp"?
            Relay.Replace("TURN_HOST",f.turnIp??""):"";
        // A missing frame API must not prevent the independent RTC rule from loading.
        return rtc+(f.canvasFrames?Frames.Replace("ALLOWED_ORIGINS",new JavaScriptSerializer().Serialize(Origins(f.canvasAllow))):"");
    }
    const string Frames=@"(() => {
      if (self===top) return;
      if (ALLOWED_ORIGINS.includes(self.origin)) return;
      try { if (self.origin!=='null' && self.origin===top.origin) return; } catch {}
      const denied=()=>{throw new DOMException('Cross-origin canvas read blocked','SecurityError')};
      for(const [type,keys] of [
        [self.HTMLCanvasElement,['toBlob','toDataURL','captureStream']],
        [self.OffscreenCanvas,['convertToBlob','transferToImageBitmap']],
        [self.CanvasRenderingContext2D,['getImageData']],
        [self.OffscreenCanvasRenderingContext2D,['getImageData']],
        [self.WebGLRenderingContext,['readPixels']],
        [self.WebGL2RenderingContext,['readPixels']]
      ]) for(const key of keys) if(type && key in type.prototype)
        Object.defineProperty(type.prototype,key,{value:denied,configurable:false,writable:false});
    })();";
    const string Off=@"(() => {
      for(const key of ['RTCPeerConnection','webkitRTCPeerConnection','RTCIceTransport','RTCRtpTransport'])
        if(key in self) Object.defineProperty(self,key,{value:undefined,writable:false,configurable:false});
    })();";
    const string Relay=@"(() => {
      const Peer=self.RTCPeerConnection;
      if(!Peer)return;
      const host='TURN_HOST';
      const restrict=config=>{
        const next={...config,iceTransportPolicy:'relay',iceTransports:'relay'};
        if(host && next.iceServers){
          // Never move a site's TURN credentials to a different server or downgrade TLS.
          const accepted=['turn:'+host,'turn:'+host+':3478'];
          next.iceServers=Array.from(next.iceServers).flatMap(server=>{
            const urls=[].concat(server.urls||server.url||[]);
            if(!urls.some(url=>accepted.some(base=>url===base||url===base+'?transport=udp')))return [];
            return [{urls:'turn:192.0.2.1:3478?transport=tcp',username:server.username,credential:server.credential}];
          });
        }
        return next;
      };
      const set=Peer.prototype.setConfiguration;
      Object.defineProperty(Peer.prototype,'setConfiguration',{
        value:function(config){return set.call(this,restrict(config))},writable:false,configurable:false
      });
      class RelayPeer extends Peer {constructor(config){super(restrict(config))}}
      for(const key of ['RTCPeerConnection','webkitRTCPeerConnection'])
        if(key in self)Object.defineProperty(self,key,{value:RelayPeer,configurable:false,writable:false});
    })();";
}
