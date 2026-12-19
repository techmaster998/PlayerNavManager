using System.Diagnostics;
using PlayerNavManager.Navigation;

namespace PlayerNavManager.Forms;

internal sealed class BakeClock : Label
{
    private readonly System.Windows.Forms.Timer timer=new(){Interval=250};
    private readonly Stopwatch watch=new();
    private double started,current,queued;
    private Func<double>? parallelRemaining;
    internal BakeClock()
    {
        AutoSize=true;
        ForeColor=Color.FromArgb(23,82,122);
        timer.Tick+=(_,_)=>UpdateTime();
    }
    internal void Begin()
    {
        parallelRemaining=null;
        watch.Restart();
        timer.Start();
    }
    internal void BeginParallel(Func<double> remaining)
    {
        Begin();
        parallelRemaining=remaining;
        UpdateTime();
    }
    internal void RefreshEstimate()=>UpdateTime();
    internal void Next(double estimate,double remaining=0)
    {
        started=watch.Elapsed.TotalSeconds;
        current=estimate;queued=remaining;
        UpdateTime();
    }
    internal double ActiveSeconds()=>watch.Elapsed.TotalSeconds-started;
    internal void StopAfterCurrent() { queued=0; UpdateTime(); }
    private void UpdateTime()=>Text=parallelRemaining==null ? BakeTime.Display(watch.Elapsed.TotalSeconds,ActiveSeconds(),current,queued) : BakeTime.Display(watch.Elapsed.TotalSeconds,0,parallelRemaining(),0);
    internal void End(string state)
    {
        timer.Stop();watch.Stop();parallelRemaining=null;
        Text=$"{state}     ·     Elapsed {watch.Elapsed.TotalSeconds:0.00} s";
        if(watch.Elapsed.TotalSeconds>=60) Text=$"{state}     ·     Elapsed {BakeTime.Duration(watch.Elapsed.TotalSeconds)}";
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
