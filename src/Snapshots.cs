using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// Same-account, same-profile snapshots. Bind each protected block to the
// snapshot, profile and block index. A protected terminator detects truncation.
static class Snapshots {
    const int Chunk=1024*1024;
    static readonly Regex Key=new Regex(@"\A\d{21}-[0-9a-f]{32}\z");
    static string Child(string dir,string name){
        if(String.IsNullOrWhiteSpace(name)||name=="."||name==".."||name.EndsWith(".")||name.EndsWith(" ")||
           name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new InvalidDataException();
        var file=Path.Combine(dir,name);
        try{if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("不处理链接或挂载目录。");}
        catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        return file;
    }
    static string Folder(string root,string id){return Child(Child(root,"snapshots"),id);}
    static string ProfilePath(string root,string id){return Child(Child(root,"profiles"),id);}
    static string[] Entries(string folder){
        if(!Directory.Exists(folder))return new string[0];
        return Directory.GetFiles(folder,"*.islet").Select(Path.GetFileNameWithoutExtension)
            .Where(k=>Key.IsMatch(k)).OrderByDescending(k=>k,StringComparer.Ordinal).ToArray();
    }
    public static object List(string root,string id){
        var folder=Folder(root,id);
        return Entries(folder).Select(key=>{
            var f=new FileInfo(Child(folder,key+".islet"));
            return new {key,bytes=f.Length,time=f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")};
        }).ToArray();
    }
    static IEnumerable<string> Files(string dir,string prefix){
        foreach(var file in Directory.EnumerateFileSystemEntries(dir)){
            string part=Path.GetFileName(file),name=prefix+part;
            Child(dir,part);
            if((File.GetAttributes(file)&FileAttributes.Directory)!=0){
                if(name=="BrowserMetrics"||name=="Crashpad"||name=="GPUPersistentCache"||name=="ShaderCache"||name=="GrShaderCache"||
                   name=="Default/Cache"||name=="Default/Code Cache"||name=="Default/GPUCache")continue;
                foreach(var sub in Files(file,name+"/"))yield return sub;
            }else yield return name;
        }
    }
    static byte[] Context(string id,string key,int index){
        return Encoding.UTF8.GetBytes("Islet1/"+id+"/"+key+"/"+index.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    // A binary record per file, batched into bounded encrypted blocks.
    static void Pack(string dir,string file,string id,string key){
        using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var output=new BinaryWriter(stream)){
            int index=0,used=0;
            var block=new byte[Chunk];
            Action flush=()=>{
                var bytes=ProtectedData.Protect(used==Chunk?block:block.Take(used).ToArray(),Context(id,key,index++),DataProtectionScope.CurrentUser);
                output.Write(bytes.Length);output.Write(bytes);used=0;
            };
            Action<byte[]> write=bytes=>{
                int pos=0;
                while(pos<bytes.Length){
                    int n=Math.Min(Chunk-used,bytes.Length-pos);
                    Buffer.BlockCopy(bytes,pos,block,used,n);used+=n;pos+=n;
                    if(used==Chunk)flush();
                }
            };
            int count=0;
            foreach(var name in Files(dir,"")){
                using(var input=new FileStream(Path.Combine(dir,name),FileMode.Open,FileAccess.Read,FileShare.Read)){
                    var path=Encoding.UTF8.GetBytes(name);
                    write(BitConverter.GetBytes(path.Length));write(path);write(BitConverter.GetBytes(input.Length));
                    for(long left=input.Length;left>0;){
                        int n=input.Read(block,used,(int)Math.Min(left,Chunk-used));
                        if(n==0)throw new EndOfStreamException();
                        used+=n;left-=n;
                        if(used==Chunk)flush();
                    }
                }
                count++;
            }
            if(count==0)throw new Exception("尚无可备份的环境资料。");
            write(BitConverter.GetBytes(0));
            if(used>0)flush();
            stream.Flush(true);
        }
    }
    static void Unpack(string file,string dir,string id,string key){
        using(var input=new BinaryReader(File.OpenRead(file))){
            byte[] block=new byte[0];int pos=0,index=0;
            Action<byte[],int> read=(dest,length)=>{
                int n=0;
                while(n<length){
                    if(pos==block.Length){
                        int size=input.ReadInt32();
                        if(size<=0||size>Chunk+16384)throw new InvalidDataException();
                        var encrypted=input.ReadBytes(size);
                        if(encrypted.Length!=size)throw new EndOfStreamException();
                        block=ProtectedData.Unprotect(encrypted,Context(id,key,index++),DataProtectionScope.CurrentUser);
                        if(block.Length==0||block.Length>Chunk)throw new InvalidDataException();
                        pos=0;
                    }
                    int take=Math.Min(length-n,block.Length-pos);
                    Buffer.BlockCopy(block,pos,dest,n,take);pos+=take;n+=take;
                }
            };
            var buffer=new byte[Chunk];
            while(true){
                read(buffer,4);
                int length=BitConverter.ToInt32(buffer,0);
                if(length==0)break;
                if(length<0||length>32768)throw new InvalidDataException();
                read(buffer,length);
                string dest=dir;
                foreach(string part in new UTF8Encoding(false,true).GetString(buffer,0,length).Split('/'))dest=Child(dest,part);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                read(buffer,8);
                long left=BitConverter.ToInt64(buffer,0);
                if(left<0)throw new InvalidDataException();
                using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    while(left>0){
                        int n=(int)Math.Min(left,Chunk);read(buffer,n);output.Write(buffer,0,n);left-=n;
                    }
                }
            }
            if(pos!=block.Length||input.BaseStream.Position!=input.BaseStream.Length)throw new InvalidDataException();
        }
    }
    static void Prune(string folder){
        foreach(var old in Entries(folder).Skip(3))File.Delete(Child(folder,old+".islet"));
    }
    public static void Backup(string root,string id,bool prune=true){
        string dir=ProfilePath(root,id),folder=Folder(root,id);
        if(!Directory.Exists(dir))throw new Exception("请先启动一次该环境，并在关闭后备份。");
        Directory.CreateDirectory(folder);
        string key=DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff",System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N");
        string tmp=Child(folder,key+".tmp");
        try{
            Pack(dir,tmp,id,key);
            File.Move(tmp,Child(folder,key+".islet"));
            if(prune)Prune(folder);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    // A crash between the two renames must not lead to a blank browser.
    public static void RecoverSwap(string root,string id){
        string dir=ProfilePath(root,id),old=ProfilePath(root,id+".previous");
        if(!Directory.Exists(dir)&&Directory.Exists(old))Directory.Move(old,dir);
    }
    public static string Restore(string root,string id,string key){
        if(!Key.IsMatch(key??""))throw new InvalidDataException();
        string folder=Folder(root,id),dir=ProfilePath(root,id),old=ProfilePath(root,id+".previous");
        string stage=ProfilePath(root,"stage-"+Guid.NewGuid().ToString("N"));
        if(Directory.Exists(old))throw new Exception("发现上次恢复保留的 .previous 资料，请先核对并移出该目录。");
        Directory.CreateDirectory(stage);
        try{
            Unpack(Child(folder,key+".islet"),stage,id,key);
            if(Directory.Exists(dir)){
                if(Directory.EnumerateFileSystemEntries(dir).Any())Backup(root,id,false);
                Directory.Move(dir,old);
            }
            try{Directory.Move(stage,dir);}
            catch{RecoverSwap(root,id);throw;}
            try{
                if(Directory.Exists(old))Directory.Delete(old,true);
                Prune(folder);
            }catch(Exception){
                return "已恢复资料，但旧文件清理失败，请检查 .previous 目录和快照占用。";
            }
            return "已恢复浏览器资料";
        }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
}
