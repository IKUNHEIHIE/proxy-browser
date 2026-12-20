using System;
using System.Linq;

// Keep a positive list of reusable settings. Never serialize the source profile here.
class PreferenceTemplate {
    public string id="",name="",engine="",lang="",size="",zoom="",start="",timezone="",geo="",cpu="",ram="",screen="",
        colorProfile="",gpuModel="",dnt="",rtcPolicy="",launchOptions="";
    public bool ipLang,ipZone,skipNetwork,noGL,noGPU,mute,restrictRtc,maximize,canvasFrames,portGuard,noWebGPU,
        preferGPU,restoreTabs,blockCanvas,blockDevices,blockXR,reduceMotion,strictGL,warp,blockCamera,blockMic,
        blockLan,varyFonts,varyCanvas,nativeAudio,nativeGpu,nativeRects;
}
partial class Workspace {
    void ChangeTemplate(Data d,Request q){
        if(q.op=="deleteTemplate"){
            if(d.templates.RemoveAll(x=>x.id==q.id)==0)throw new Exception("找不到此模板。");
            return;
        }
        string name=(q.name??"").Trim();
        if(name==""||name.Length>40||name.Any(Char.IsControl)||d.templates.Count>=100||
            d.templates.Any(x=>name.Equals(x.name,StringComparison.OrdinalIgnoreCase)))
            throw new Exception("请使用不重复的模板名称，最多 40 个字符，可保存 100 个模板。");
        if(q.profile==null)throw new Exception("缺少模板设置。");
        var entry=json.Deserialize<PreferenceTemplate>(json.Serialize(q.profile));
        entry.id=Id();entry.name=name;
        if(entry.geo=="custom")entry.geo="block";
        if(entry.rtcPolicy=="udp")entry.rtcPolicy="off";
        var profile=json.Deserialize<Profile>(json.Serialize(entry));
        profile.seed=Engines.IsFingerprint(profile.engine)?1:0;
        profile.Check(new Data());
        d.templates.Add(entry);
    }
}
