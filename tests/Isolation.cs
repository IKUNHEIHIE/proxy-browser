using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

class Isolation {
    static void Visit(string root,Profile p,string address,string phase){
        using(var browser=new Browser(p,null,root,address+"?id="+p.name+"&phase="+phase)){
            try {
                for(int i=0;i<100&&browser.Alive;i++){
                    Thread.Sleep(200);
                    browser.proc.Refresh();
                    var title=browser.proc.MainWindowTitle;
                    if(title.Contains("Islet-FAIL"))throw new Exception(title);
                    if(title.Contains("Islet-PASS-"+p.name+"-"+phase)){
                        Console.WriteLine("PASS "+p.engine+" "+p.name+" "+phase);
                        return;
                    }
                }
                throw new Exception("No result for "+p.engine+" "+p.name);
            }finally{
                browser.Close();
                if(!browser.proc.WaitForExit(10000))throw new Exception("Close timeout");
            }
        }
    }
    static int Main(string[] args){
        try {
            var serializer=new JavaScriptSerializer();
            int count=0;
            foreach(var engine in Engines.List()){
                string root=Path.Combine(args[0],"case"+(++count));
                var w=new Workspace(root);
                var items=new[]{"A","B"}.Select(name=>new {name,engine=engine.key,network="system",blockDevices=true,blockXR=true}).ToArray();
                w.Dispatch(serializer.Serialize(new {op="add",items}));
                var profiles=new Workspace(root).data.profiles.OrderBy(x=>x.name).ToArray();
                if(profiles.Length!=2||profiles[0].id==profiles[1].id)throw new Exception("Duplicate ID");
                foreach(var phase in new[]{"write","read"})
                    foreach(var profile in profiles)Visit(root,profile,args[1]+"/case"+count+"/",phase);
                profiles[0].id=profiles[1].id;
                File.WriteAllText(Path.Combine(root,"workspace.json"),serializer.Serialize(new Data{profiles=profiles.ToList()}));
                var repaired=new Workspace(root);
                if(repaired.recovery==""||repaired.data.profiles.Select(x=>x.id).Distinct().Count()!=2)
                    throw new Exception("Duplicate profile not recovered");
                File.WriteAllText(Path.Combine(root,"workspace.json.good"),File.ReadAllText(Directory.GetFiles(root,"*.damaged-*").Single()));
                File.WriteAllText(Path.Combine(root,"workspace.json"),File.ReadAllText(Path.Combine(root,"workspace.json.good")));
                try {new Workspace(root);}
                catch(Exception e){if(e.Message.Contains("重复"))continue;throw;}
                throw new Exception("Duplicate profile accepted");
            }
            if(count==0)throw new Exception("No engines");
            Console.WriteLine("PASS "+count+" engines, six storage checks, duplicate ID rejection");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
}
