namespace PlayerNavManager.Navigation;

// A size-based prior for the first OBJ. Replace it with measured throughput
// as successful bakes arrive. Repeated individual bakes use their own history.
internal sealed class BakeTime
{
    private double seconds,weight;
    private readonly Dictionary<(string,double,Settings),double> known=new();
    internal static double Weight(string path)
    {
        try { return 1+new FileInfo(path).Length/(16.0*1024*1024); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { return 1; }
    }
    internal double Estimate(string path,double units,Settings settings) =>
        known.GetValueOrDefault((path,units,settings),units*(seconds+2)/(weight+2));
    internal void Record(string path,double units,Settings settings,double elapsed)
    {
        if(elapsed<=0) return;
        seconds+=elapsed;weight+=units;
        known[(path,units,settings)]=elapsed;
    }
    // Simulate dispatching queued jobs to the next available worker.
    internal static double ParallelRemaining(int workers,IEnumerable<double> active,IEnumerable<double> queued)
    {
        var slots=active.Select(x=>Math.Max(0,x)).ToList();
        while(slots.Count<Math.Max(1,workers)) slots.Add(0);
        foreach(double estimate in queued)
        {
            int i=slots.IndexOf(slots.Min());
            slots[i]+=Math.Max(0,estimate);
        }
        return slots.Max();
    }
    internal static string Duration(double seconds)
    {
        long s=(long)Math.Max(0,seconds);
        return $"{s/3600:00}:{s/60%60:00}:{s%60:00}";
    }
    internal static string Display(double elapsed,double active,double estimate,double queued)
    {
        // A slow current bake cannot consume the estimate for untouched files.
        double left=Math.Max(0,estimate-active)+queued;
        string remaining=left>0 ? "~"+Duration(Math.Ceiling(left)) : "recalculating…";
        return $"Elapsed {Duration(elapsed)}     ·     Estimated remaining {remaining}";
    }
}
