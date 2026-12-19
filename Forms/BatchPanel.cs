using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;

internal sealed class BatchPanel : UserControl
{
    readonly NavigationPanel navigation;
    readonly BakeClock clock=new();
    readonly Button scan=new(){Text="Scan OBJ folder",AutoSize=true};
    readonly Button run=new(){Text="Bake missing",AutoSize=true,Enabled=false};
    readonly Button stop=new(){Text="Stop after current",AutoSize=true,Enabled=false};
    readonly Label status=new(){AutoSize=true,Text="Save both default folders on Installation, then scan."};
    readonly Label paths=new(){AutoSize=true};
    readonly ProgressBar progress=new(){Dock=DockStyle.Fill};
    readonly ListView list=new(){Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,ShowItemToolTips=true};
    BatchItem[] items=[];
    bool stopping;
    internal bool Running { get; private set; }

    internal BatchPanel(NavigationPanel panel)
    {
        navigation=panel;
        Dock=DockStyle.Fill;
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=7};
        for(int i=0;i<5;i++) grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Absolute,22));
        grid.RowStyles.Add(new(SizeType.Percent,100));
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true};
        buttons.Controls.AddRange([scan,run,stop]);
        grid.Controls.Add(paths,0,0);
        grid.Controls.Add(new Label{Text="Uses Navigation bake settings. Only missing zones will be written. Existing files are kept.",AutoSize=true},0,1);
        grid.Controls.Add(buttons,0,2);
        grid.Controls.Add(status,0,3);
        grid.Controls.Add(clock,0,4);
        grid.Controls.Add(progress,0,5);
        list.Columns.Add("Source OBJ",280);
        list.Columns.Add("Output",315);
        list.Columns.Add("Status",385);
        grid.Controls.Add(list,0,6);
        Controls.Add(grid);
        scan.Click+=(_,_)=>Scan();
        run.Click+=async (_,_)=>await Run();
        stop.Click+=(_,_)=>{ stopping=true; clock.StopAfterCurrent(); stop.Enabled=false; status.Text="Stopping after this zone…"; };
        ResetFolders();
    }

    internal void ResetFolders()
    {
        paths.Text=$"OBJ    {navigation.Folders.Obj}\nPNAV  {navigation.Folders.Output}";
        paths.UseMnemonic=false;
        clock.Text="";
        items=[]; list.Items.Clear(); run.Enabled=false; progress.Value=0;
        status.Text="Select Scan OBJ folder to review the queue.";
    }

    private void Scan()
    {
        ResetFolders();
        try
        {
            items=Batch.Scan(navigation.Folders.Obj,navigation.Folders.Output);
            foreach(var item in items)
                list.Items.Add(new ListViewItem(new[]{Path.GetFileName(item.File),Path.GetFileName(item.Output)??"—",item.Status}));
            int n=items.Count(i=>i.Status=="Ready");
            progress.Maximum=Math.Max(1,n);
            status.Text=$"{items.Length} files · {n} ready · {items.Length-n} skipped";
            run.Enabled=n>0;
        }
        catch(Exception ex) { status.Text=ex.Message; }
    }

    private async Task Run()
    {
        if(Running || navigation.Busy) { status.Text="Wait for the current bake to finish."; return; }
        var config=navigation.BakeSettings();
        var queue=items.Where(i=>i.Status=="Ready").Select(i=>(i.File,Units:BakeTime.Weight(i.File))).ToArray();
        var timing=navigation.Timing;
        Running=true; stopping=false; scan.Enabled=run.Enabled=false; stop.Enabled=true;
        var tabs=(TabControl)Parent!.Parent!;
        tabs.Selecting+=Stay;
        int saved=0,failed=0;
        clock.Begin();
        try
        {
            for(int i=0;i<items.Length && !stopping;i++)
            {
                var item=items[i];
                if(item.Status!="Ready") continue;
                var job=queue[progress.Value];
                clock.Next(timing.Estimate(job.File,job.Units,config),
                    queue.Skip(progress.Value+1).Sum(q=>timing.Estimate(q.File,q.Units,config)));
                var row=list.Items[i];
                row.EnsureVisible();
                row.SubItems[2].Text="Baking…";
                status.Text=$"{progress.Value+1} / {progress.Maximum}    {Path.GetFileName(item.File)}";
                try
                {
                    string result=await Task.Run(()=>Batch.Bake(item,config));
                    row.SubItems[2].Text=result;
                    if(result.StartsWith("Saved"))
                    {
                        saved++;
                        timing.Record(job.File,job.Units,config,clock.ActiveSeconds());
                    }
                }
                catch(Exception ex)
                {
                    row.ToolTipText=row.SubItems[2].Text="Failed · "+ex.Message;
                    failed++;
                }
                row.SubItems[2].Text+=$" · {clock.ActiveSeconds():0.0} s";
                progress.Value++;
            }
            status.Text=$"{(stopping?"Stopped":"Finished")} · {saved} saved · {failed} failed · {items.Length-saved-failed} skipped or pending. Scan again to resume.";
        }
        finally { clock.End(stopping?"Stopped":"Finished"); tabs.Selecting-=Stay; Running=false; scan.Enabled=true; stop.Enabled=false; }
        void Stay(object? sender,TabControlCancelEventArgs e) => e.Cancel=e.TabPage!=Parent;
    }
}
