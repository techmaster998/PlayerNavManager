using PlayerNavManager.Navigation;
internal static class TimingChecks
{
    internal static void Run()
    {
        var model=new BakeTime();
        var cfg=new Settings();
        double initial=model.Estimate("city",10,cfg);
        model.Record("city",10,cfg,32);
        if(model.Estimate("city",10,cfg)!=32 || model.Estimate("other",10,cfg)<=initial ||
           model.Estimate("city",10,cfg with {Cell=.4f})==32)
            throw new Exception("Estimates did not adapt to measured bakes.");
        if(BakeTime.Duration(90061.9)!="25:01:01" ||
           !BakeTime.Display(3661,7,12,60).Contains("01:01:01") ||
           !BakeTime.Display(3661,7,12,60).EndsWith("00:01:05") ||
           !BakeTime.Display(3661,70,12,60).EndsWith("00:01:00") ||
           !BakeTime.Display(3661,7,12,0).EndsWith("00:00:05") ||
           !BakeTime.Display(3661,13,12,0).Contains("recalculating"))
            throw new Exception("Incorrect elapsed or remaining time.");
        Console.WriteLine("Timing checks passed.");
    }
}
