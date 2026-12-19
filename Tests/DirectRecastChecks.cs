using PlayerNavManager.Navigation;
using System.Diagnostics;

internal static class DirectRecastChecks
{
    internal static void Compare(Source source,Settings settings)
    {
        byte[] Bake(bool legacy)
        {
            long before=GC.GetAllocatedBytesForCurrentThread();
            var watch=Stopwatch.StartNew();
            var mesh=Baker.Build(source,settings,legacyProvider:legacy);
            watch.Stop();
            Console.WriteLine($"{source.Name}: {(legacy?"legacy":"direct")} {watch.Elapsed.TotalMilliseconds:F1} ms, {GC.GetAllocatedBytesForCurrentThread()-before:N0} allocated bytes");
            using var stream=new MemoryStream();
            Cache.Write(stream,mesh);
            return stream.ToArray();
        }
        var old=Bake(true);
        var current=Bake(false);
        if(!old.AsSpan().SequenceEqual(current)) throw new Exception("Direct Recast PNAV differs from legacy provider.");
    }
    internal static void Run()
    {
        var demo=Source.Demo();
        Compare(demo,new());
        Compare(demo,new(Detail:true));
        Compare(demo with {Vertices=[..demo.Vertices,9000,5000,9000]},new(Detail:true));
        // Sloped surface exercises walkability and detail reconstruction.
        var slope=demo with {Vertices=demo.Vertices.Select((v,i)=>i%3==1?demo.Vertices[i-1]*.1f:v).ToArray()};
        Compare(slope,new(Detail:true));
    }
}
