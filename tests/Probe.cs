using System;
using System.IO;
using System.Web.Script.Serialization;
class ProbeTest {
    static int Main(string[] args){
        var json=new JavaScriptSerializer();
        if(args.Length==1&&args[0]=="--first-two"){
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IsletBrowser");
            var w=new Workspace(dir);
            if(w.data.nodes.Count<2)return 2;
            int failures=0;
            for(int i=0;i<2;i++){
                var r=json.Deserialize<ProbeResult>(w.Dispatch(json.Serialize(new{op="connect",id=w.data.nodes[i].id})));
                Console.WriteLine("Node "+(i+1)+" "+json.Serialize(r));
                if(!r.ok)failures++;
            }
            return failures;
        }
        // Closed loopback service: local SOCKS success must not imply HTTPS success.
        var dummy=new Node{name="fixture"};
        dummy.Set("socks5://127.0.0.1:1");
        var failure=Connectivity.Check(dummy);
        Console.WriteLine(json.Serialize(failure));
        return failure.ok||failure.detail==""?1:0;
    }
}
