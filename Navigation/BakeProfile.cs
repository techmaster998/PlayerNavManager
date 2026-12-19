using System.Diagnostics;
using System.Globalization;

namespace PlayerNavManager.Navigation;

// Each batch owns its log. Writes are serialized; no geometry is retained.
internal sealed class BakeProfile : IDisposable
{
    readonly object gate=new();
    StreamWriter? writer;
    readonly Stopwatch watch=Stopwatch.StartNew();
    internal string PathName { get; }
    internal string? Error { get; private set; }
    internal BakeProfile(string directory,int workers,int jobs,Settings settings)
    {
        PathName=Path.Combine(directory,$"bake-profile-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.tsv");
        try
        {
            Directory.CreateDirectory(directory);
            writer=new StreamWriter(PathName){AutoFlush=true};
            writer.WriteLine("utc\tbatch_seconds\tzone\tstage\tstage_ms\tprocess_heap_bytes\tprocess_allocated_bytes\tgc0\tgc1\tgc2\tdetails");
            Write("","START",0,$"workers={workers}; jobs={jobs}; logical_cpu={Environment.ProcessorCount}; available_memory={GC.GetGCMemoryInfo().TotalAvailableMemoryBytes}; manager={typeof(BakeProfile).Assembly.GetName().Version}; {settings}");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Error=ex.Message; }
    }
    static string Clean(string value)=>value.Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
    internal void Write(string zone,string stage,double ms,string details="")
    {
        lock(gate)
        {
            if(writer==null || Error!=null) return;
            try
            {
                writer.WriteLine(FormattableString.Invariant($"{DateTime.UtcNow:O}\t{watch.Elapsed.TotalSeconds:F3}\t{Clean(zone)}\t{stage}\t{ms:F3}\t{GC.GetTotalMemory(false)}\t{GC.GetTotalAllocatedBytes(false)}\t{GC.CollectionCount(0)}\t{GC.CollectionCount(1)}\t{GC.CollectionCount(2)}\t{Clean(details)}"));
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Error=ex.Message; }
        }
    }
    public void Dispose()
    {
        lock(gate)
        {
            try { writer?.Dispose(); }
            catch(IOException ex) { Error=ex.Message; }
            writer=null;
        }
    }
}
internal sealed class BakeProbe(BakeProfile profile,string zone)
{
    readonly Stopwatch total=Stopwatch.StartNew();
    readonly Stopwatch stage=Stopwatch.StartNew();
    long allocated=GC.GetAllocatedBytesForCurrentThread();
    internal void Mark(string name,string details="")
    {
        double ms=stage.Elapsed.TotalMilliseconds;
        long bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        profile.Write(zone,name,ms,$"{details}; worker_allocated_bytes={bytes}");
        allocated=GC.GetAllocatedBytesForCurrentThread();
        stage.Restart();
    }
    // Native timers may nest; these rows are diagnostic, not additive stage totals.
    internal void Telemetry(string name,double ms)
    {
        stage.Stop();
        long before=GC.GetAllocatedBytesForCurrentThread();
        profile.Write(zone,"RECAST_TIMER",ms,$"timer={name}; nested=true");
        allocated+=GC.GetAllocatedBytesForCurrentThread()-before;
        stage.Start();
    }
    internal void End(string result)=>profile.Write(zone,"ZONE_END",total.Elapsed.TotalMilliseconds,result);
}
