using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

partial class Workspace {
    public string recovery="";
    static bool ValidId(string s){return Regex.IsMatch(s??"",@"\A[a-f0-9]{32}\z");}
    Data ReadConfig(string file){
        var raw=File.ReadAllText(file,new UTF8Encoding(false,true));
        var obj=json.DeserializeObject(raw) as Dictionary<string,object>;
        if(obj==null||!new[]{"profiles","nodes","groups","seq"}.All(obj.ContainsKey))
            throw new InvalidDataException("工作区缺少必要字段。");
        var d=json.Deserialize<Data>(raw);
        if(d.templates==null||d.templates.Count>100||d.templates.Any(t=>t==null||!ValidId(t.id)||String.IsNullOrWhiteSpace(t.name))||
           d.templates.Select(t=>t.id).Distinct().Count()!=d.templates.Count||
           d.networkOptions==null||!d.networkOptions.Valid()||d.exits==null||d.subscriptions==null||d.subscriptions.Any(s=>s==null||!ValidId(s.id)||String.IsNullOrEmpty(s.secret))||
           d.profiles==null||d.nodes==null||d.groups==null||d.seq<0||
           d.profiles.Any(f=>f==null||!ValidId(f.id)||String.IsNullOrWhiteSpace(f.name)||String.IsNullOrWhiteSpace(f.engine))||
           d.profiles.Select(f=>f.id).Distinct().Count()!=d.profiles.Count||
           d.profiles.Where(f=>f.seed>0).GroupBy(f=>f.seed).Any(g=>g.Count()>1)||
           d.nodes.Any(n=>n==null||n.checks==null||!ValidId(n.id)||String.IsNullOrEmpty(n.secret))||
           d.nodes.Select(n=>n.id).Distinct().Count()!=d.nodes.Count||
           d.groups.Any(String.IsNullOrWhiteSpace)||d.profiles.Any(f=>
              (!String.IsNullOrEmpty(f.proxy)&&!d.nodes.Any(n=>n.id==f.proxy))||
              (f.requireProxy&&(String.IsNullOrEmpty(f.proxy)||!f.restrictRtc))))
            throw new InvalidDataException("工作区内容无效、重复或缺少代理。");
        return d;
    }
    internal static void WriteAtomic(string file,string raw,string previous){
        var tmp=file+"."+Id()+".tmp";
        try{
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var bytes=Encoding.UTF8.GetBytes(raw);
                output.Write(bytes,0,bytes.Length);
                output.Flush(true);
            }
            if(File.Exists(file))File.Replace(tmp,file,previous);
            else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    Data LoadConfig(){
        string reason="";
        foreach(var file in new[]{path,path+".good",path+".bak"}){
            if(!File.Exists(file))continue;
            Data d;
            try{d=ReadConfig(file);}
            catch(Exception ex){
                if(ex is UnauthorizedAccessException || (ex is IOException && !(ex is InvalidDataException)))throw;
                if(reason=="")reason=ex is InvalidDataException?ex.Message:"工作区无法解析。";
                continue;
            }
            if(file==path&&!File.Exists(path+".good")){
                try{WriteAtomic(path+".good",json.Serialize(d),null);}
                catch(Exception){recovery="无法创建最新配置副本，请检查磁盘空间及权限。";}
            }
            if(file!=path){
                string old=path+".damaged-"+Id();
                WriteAtomic(path,json.Serialize(d),old);
                recovery="工作区配置已从 "+Path.GetFileName(file)+" 自动恢复。"+
                    (File.Exists(old)?"原文件保留为 "+Path.GetFileName(old)+"。":"")+"请核对环境与代理绑定。";
            }
            return d;
        }
        if(reason!=""||Directory.Exists(Path.Combine(root,"profiles"))&&Directory.EnumerateFileSystemEntries(Path.Combine(root,"profiles")).Any())
            throw new Exception(reason+"没有可恢复的配置，已停止加载并保留现有资料。请检查 "+root);
        return new Data();
    }
    void Save(Data next){
        var raw=json.Serialize(next);
        WriteAtomic(path,raw,path+".bak");
        data=next;
        try{WriteAtomic(path+".good",raw,null);}
        catch(Exception){recovery="配置已保存，最新副本写入失败，请检查磁盘空间和目录权限。";}
    }
}
