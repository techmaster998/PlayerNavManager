using System.Diagnostics;
using PlayerNavManager.Navigation;

internal static class PerformanceChecks
{
    internal static void Run()
    {
        static void Measure(string label,Action action)
        {
            for(int i=0;i<5;i++) action();
            var times=new double[100];
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<times.Length;i++)
            {
                long t=Stopwatch.GetTimestamp();
                action();
                times[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            }
            long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
            Array.Sort(times);
            Console.WriteLine(FormattableString.Invariant($"BENCH {label} n=100 p50_ms={times[49]:F4} p95_ms={times[94]:F4} p99_ms={times[98]:F4} max_ms={times[99]:F4} thread_bytes_per_op={allocated/100}"));
        }
        var demo=Source.Demo();
        var settings=new Settings(Detail:true);
        var mesh=Baker.Build(demo,settings);
        using var stream=new MemoryStream();
        Cache.Write(stream,mesh);
        var raw=stream.ToArray();
        Console.WriteLine($"BENCH runtime={Environment.Version} polygons={mesh.Polygons.Length} bytes={raw.Length}");
        Measure("demo_detail_bake",()=>{if(Baker.Build(demo,settings).Polygons.Length!=mesh.Polygons.Length)throw new InvalidDataException();});
        Measure("read_mesh",()=>{using var input=new MemoryStream(raw,false);if(Cache.Read(input).Polygons.Length!=mesh.Polygons.Length)throw new InvalidDataException();});
        foreach(var profile in new[]{CompressionProfile.Fast,CompressionProfile.Compact})
        {
            var encoded=PNavCodec.Encode(raw,profile);
            Measure(profile+"_encode",()=>{if(PNavCodec.Encode(raw,profile).Length!=encoded.Length)throw new InvalidDataException();});
            Measure(profile+"_decode_verify",()=>{using var input=new MemoryStream(encoded,false);if(!PNavCodec.Decode(input).AsSpan().SequenceEqual(raw))throw new InvalidDataException();});
        }
        var builder=new GateRouteBuilder(mesh,default);
        int left=Enumerable.Range(0,mesh.Centers.Length).MinBy(i=>mesh.Centers[i].X);
        int right=Enumerable.Range(0,mesh.Centers.Length).MaxBy(i=>mesh.Centers[i].X);
        GateRouteBuilder.Endpoint entry=new(1,mesh.Centers[left],[left]), exit=new(2,mesh.Centers[right],[right]);
        Measure("gate_tree",()=>{if(!builder.Build(entry,[exit],default,(_,_,_)=>{}).Any())throw new InvalidDataException();});
    }
}
