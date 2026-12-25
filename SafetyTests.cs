#if SELFTEST
using System.IO;
namespace MysteriousGateway;
public partial class MainWindow{
    sealed class Stalled:MemoryStream{
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancel=default){
            await Task.Delay(-1,cancel);return 0;
        }
    }
    static async Task TestSafety(){
        var root=Path.Combine(Path.GetTempPath(),"MG-test-"+Guid.NewGuid());
        Directory.CreateDirectory(root);
        try{
            try{Safety.Space(root,1_000_000,1000);throw new Exception("space");}catch(IOException){}
            using var slow=new Stalled();
            try{await Safety.Read(slow,new byte[2],default,50);throw new Exception("timeout");}catch(IOException){}
            using var cts=new CancellationTokenSource();cts.Cancel();
            try{await Safety.Read(slow,new byte[2],cts.Token);throw new Exception("cancel");}catch(OperationCanceledException){}
            var log=Path.Combine(root,"Gateway-20250101-010203-123-22.log");
            var user=Path.Combine(root,"user.log");
            foreach(var path in new[]{log,user}){File.WriteAllText(path,"");File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-40));}
            Safety.Prune(root);
            if(File.Exists(log)||!File.Exists(user))throw new Exception("retention");
            string live=Path.Combine(root,"update"),src=live+".src",old=live+".bak",extra=live+".new",re=live+".dir";
            File.WriteAllText(live,"before");File.WriteAllText(src,"after");
            Directory.CreateDirectory(re);File.WriteAllText(Path.Combine(re,"script.py"),"safe");
            using(var tx=new Recovery()){
                tx.Before(live,src,old);File.Replace(src,live,old);
                tx.Before(extra,src,null);File.WriteAllText(extra,"new");
                tx.Before(re,re+".stage",re+".old",true);
                Directory.Move(re,re+".old");Directory.CreateDirectory(re);
                // Simulate process loss before the successful commit marker.
            }
            if(!Recovery.Pending)throw new Exception("pending");
            Recovery.Restore();Recovery.Restore();
            if(File.ReadAllText(live)!="before"||File.Exists(extra)||File.ReadAllText(Path.Combine(re,"script.py"))!="safe"||Recovery.Pending)throw new Exception("restart recovery");
            using(var tx=new Recovery()){tx.Before(live,src,old);tx.Finish();}
            if(Recovery.Pending)throw new Exception("commit");
            File.WriteAllText("safety-test.log","OK restart / commit / interrupted download / disk space / retention");
        }finally{CleanRE(root);}
    }
}
#endif
