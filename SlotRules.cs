namespace MysteriousGateway;
internal static class SlotRules
{
    internal static string Match(List<string> cu,List<string> re){
        if(cu.Count!=1||re.Count!=1||re[0]==""||(cu[0]!=""&&cu[0]!=re[0]))return "";
        return re[0];
    }
    internal static IEnumerable<string> Args(string path,string root,string razor,bool resume){
        foreach(var a in new[]{"-settings",path,"-ip","mw-shard.pl","-port","5001","-uopath",root,"-no_server_ping","-encryption","0","-plugins",razor,"-clientversion","6.0.14.3","-reconnect","False"})yield return a;
        if(resume)yield return "-skiploginscreen";
        yield return "-autologin";
        yield return resume?"True":"False";
    }
}

// Called only on the dispatcher. Group losses observed within one second.
internal sealed class SlotOrder
{
    readonly Dictionary<int,long> waiting=new();
    public void Add(int id,long now)=>waiting[id]=now;
    public void Remove(int id)=>waiting.Remove(id);
    public bool First(int id){
        if(!waiting.ContainsKey(id))return false;
        long until=waiting.Values.Min()+1000;
        return waiting.Where(p=>p.Value<=until).Min(p=>p.Key)==id;
    }
    public bool Pending=>waiting.Count!=0;
}
