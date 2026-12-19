using System.Text;

namespace PlayerNavManager.Navigation;

internal sealed record MapChoice(string Label,HashSet<int>? Ids)
{
    public override string ToString()=>Label;

    // Keep routing on the full graph. Floor and region selections are view filters.
    internal static List<MapChoice> Build(Surface mesh,byte[]? maps)
    {
        var choices=new List<MapChoice>{new("Entire zone",null)};
        if(maps!=null)
            foreach(var g in Enumerable.Range(0,maps.Length).GroupBy(i=>maps[i]).OrderBy(g=>g.Key))
                choices.Add(new($"Map {g.Key}   ·   {g.Count():N0} polygons",g.ToHashSet()));
        var groups=new List<HashSet<int>>();
        var seen=new bool[mesh.Polygons.Length];
        for(int i=0;i<seen.Length;i++)
        {
            if(seen[i]) continue;
            var q=new Queue<int>(); q.Enqueue(i); seen[i]=true;
            var group=new HashSet<int>();
            while(q.TryDequeue(out int n))
            {
                group.Add(n);
                foreach(int j in mesh.Polygons[n].Links)
                    if(j>=0 && !seen[j]) { seen[j]=true; q.Enqueue(j); }
            }
            groups.Add(group);
        }
        foreach(var g in groups.OrderByDescending(g=>g.Count))
            choices.Add(new($"Region {g.Min()}   ·   {g.Count():N0} polygons",g));
        return choices;
    }
    internal static byte[]? Read(string file,Stream pnav,int count)
    {
        if(!File.Exists(file)) return null;
        using var f=File.OpenRead(file);
        if(f.Length>count+64 || f.Length<=count) return null;
        long hash=0;
        pnav.Position=0;
        int b;
        while((b=pnav.ReadByte())>=0) hash=(hash*31+b)%2147483647;
        var header=Encoding.ASCII.GetBytes($"PMAP1 {hash} {count}\n");
        if(f.Length!=header.Length+count) return null;
        var bytes=new byte[header.Length];f.ReadExactly(bytes);
        if(!bytes.SequenceEqual(header)) return null;
        var ids=new byte[count];f.ReadExactly(ids);
        return ids;
    }
}
