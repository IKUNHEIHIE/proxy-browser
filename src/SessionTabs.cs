using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Read only this environment's latest Chromium window session, never Tabs_*
// (recently closed tabs). Command IDs: components/sessions/core/session_service_commands.cc.
// No second copy of browsing history is written to the workspace or logs.
sealed class SessionTabs {
    internal readonly List<string> urls=new List<string>();
    internal int selected;
    sealed class Tab {
        public int window=-1,index=-1,navigation=-1;
        public Dictionary<int,string> entries=new Dictionary<int,string>();
    }
    static string WebUrl(byte[] bytes){
        int length=BitConverter.ToInt32(bytes,12);
        if(length<=0||length>32768||length>bytes.Length-16)return null;
        string text=new UTF8Encoding(false,true).GetString(bytes,16,length);
        Uri url;
        if(text.Any(Char.IsControl)||!Uri.TryCreate(text,UriKind.Absolute,out url)||
            (url.Scheme!="https"&&url.Scheme!="http")||url.UserInfo!=""||url.Host=="")return null;
        return url.AbsoluteUri;
    }
    internal static SessionTabs Load(string dir){
        try{
            var folder=new DirectoryInfo(Path.Combine(dir,"Default","Sessions"));
            if(!folder.Exists||(folder.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            var latest=folder.EnumerateFiles("Session_*").Where(f=>f.Name.Length>8&&
                f.Name.Skip(8).All(c=>c>='0'&&c<='9')).OrderByDescending(f=>f.Name.Length)
                .ThenByDescending(f=>f.Name,StringComparer.Ordinal).FirstOrDefault();
            if(latest==null||latest.Length>64*1024*1024||(latest.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            using(var file=new BinaryReader(File.OpenRead(latest.FullName)))return Read(file);
        }catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
        catch(DecoderFallbackException){return null;}
    }
    static SessionTabs Read(BinaryReader file){
        // SNSS v3 uses uint16 frame lengths including the one-byte command.
        if(file.ReadInt32()!=0x53534e53||file.ReadInt32()!=3)return null;
        var tabs=new Dictionary<int,Tab>();
        var windows=new HashSet<int>();
        var selected=new Dictionary<int,int>();
        int active=-1,frames=0;
        bool complete=false;
        while(file.BaseStream.Position<file.BaseStream.Length){
            int length=file.ReadUInt16();
            if(length<1||++frames>200000)return null;
            int command=file.ReadByte();
            byte[] data=file.ReadBytes(length-1);
            if(data.Length!=length-1)return null;
            if(command==255){complete=true;continue;}
            if(data.Length<4)continue;
            int first=BitConverter.ToInt32(data,0);
            if(command==16){tabs.Remove(first);continue;}
            if(command==17){windows.Remove(first);continue;}
            if(command==20){active=first;continue;}
            if(data.Length<8)continue;
            int second=BitConverter.ToInt32(data,4);
            if(command==9){if(second==0)windows.Add(first);else windows.Remove(first);continue;}
            if(command==8){selected[first]=second;continue;}
            if(command!=0&&command!=2&&command!=5&&command!=6&&command!=7&&command!=11&&command!=24)continue;
            // SetTabWindow stores window then tab. Navigation commands have a Pickle header.
            int id=command==0||command==6?second:first;
            Tab tab;
            if(!tabs.TryGetValue(id,out tab))tabs[id]=tab=new Tab();
            switch(command){
                case 0:tab.window=first;break;
                case 2:tab.index=second;break;
                case 7:tab.navigation=second;break;
                case 6:
                    if(data.Length<16||first!=data.Length-4)return null;
                    tab.entries[BitConverter.ToInt32(data,8)]=WebUrl(data);
                    break;
                case 5:case 11:case 24:
                    if(command==24&&data.Length<12)return null;
                    int start=command==11?0:second;
                    int count=command==24?BitConverter.ToInt32(data,8):command==11?second:Int32.MaxValue-start;
                    if(start<0||count<=0||count>Int32.MaxValue-start)return null;
                    int end=start+count;
                    tab.entries=tab.entries.Where(x=>x.Key<start||x.Key>=end)
                        .ToDictionary(x=>x.Key<start?x.Key:x.Key-count,x=>x.Value);
                    if(tab.navigation>=end)tab.navigation-=count;
                    else if(tab.navigation>=start)tab.navigation=-1;
                    break;
            }
        }
        if(!complete)return null;
        var result=new SessionTabs();
        foreach(var t in tabs.Values.Where(t=>windows.Contains(t.window)).OrderBy(t=>t.window).ThenBy(t=>t.index)){
            string url;
            if(t.navigation<0||!t.entries.TryGetValue(t.navigation,out url)||url==null)continue;
            int index;
            if(t.window==active&&selected.TryGetValue(t.window,out index)&&t.index==index)
                result.selected=result.urls.Count;
            result.urls.Add(url);
        }
        return result.urls.Count==0?null:result;
    }
}
