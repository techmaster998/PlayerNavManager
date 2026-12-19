using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;

internal sealed class BatchPanel : UserControl
{
    readonly NavigationPanel navigation;
    readonly BakeClock clock=new();
    readonly Button scan=new(){Text="Scan OBJ folder",AutoSize=true};
    readonly Button run=new(){Text="Bake missing",AutoSize=true,Enabled=false};
    readonly Button stop=new(){Text="Stop after current",AutoSize=true,Enabled=false};
    readonly NumericUpDown workers=new(){Minimum=1,Maximum=Math.Min(8,Math.Max(1,Environment.ProcessorCount)),Value=Math.Min(2,Environment.ProcessorCount),Width=50};
    readonly CheckBox upgrade=new(){Text="Upgrade v1 to v2",AutoSize=true};
    readonly Label status=new(){AutoSize=true,Text="Save both default folders on Installation, then scan."};
    readonly Button logs=new(){Text="Open profile folder",AutoSize=true};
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
        buttons.Controls.AddRange([scan,run,stop,new Label{Text="Workers",AutoSize=true},workers,upgrade,logs]);
        grid.Controls.Add(paths,0,0);
        grid.Controls.Add(new Label{Text="Uses Navigation bake settings. Missing zones are baked; optional v1 upgrade preserves files until validated.",AutoSize=true},0,1);
        grid.Controls.Add(buttons,0,2);
        grid.Controls.Add(status,0,3);
        grid.Controls.Add(clock,0,4);
        grid.Controls.Add(progress,0,5);
        list.Columns.Add("Source OBJ",280);
        list.Columns.Add("Output",315);
        list.Columns.Add("Status",385);
        grid.Controls.Add(list,0,6);
        Controls.Add(grid);
        logs.Click+=(_,_)=>{ try { var dir=ProfileFolder(); Directory.CreateDirectory(dir); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir){UseShellExecute=true}); } catch(Exception ex) { status.Text=ex.Message; } };
        scan.Click+=(_,_)=>Scan();
        run.Click+=async (_,_)=>await Run();
        stop.Click+=(_,_)=>{ stopping=true; clock.RefreshEstimate(); stop.Enabled=false; status.Text="Stopping after active zones…"; };
        upgrade.CheckedChanged+=(_,_)=>ResetFolders();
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
            items=Batch.Scan(navigation.Folders.Obj,navigation.Folders.Output,upgrade.Checked);
            foreach(var item in items)
                list.Items.Add(new ListViewItem(new[]{Path.GetFileName(item.File),Path.GetFileName(item.Output)??"—",item.Status}));
            int n=items.Count(i=>i.Status=="Ready");
            progress.Maximum=Math.Max(1,n);
            status.Text=$"{items.Length} files · {n} ready · {items.Length-n} skipped";
            run.Enabled=n>0;
        }
        catch(Exception ex) { status.Text=ex.Message; }
    }

    private static string ProfileFolder()=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PlayerNavManager","Profiles");

    private async Task Run()
    {
        if(Running || navigation.Busy) { status.Text="Wait for the current bake to finish."; return; }
        var config=navigation.BakeSettings();
        if(upgrade.Checked && !config.Detail) { status.Text="Enable experimental terrain detail on Navigation first."; return; }
        var queue=items.Select((item,index)=>(item,index)).Where(x=>x.item.Status=="Ready").ToArray();
        int count=(int)workers.Value, next=0,active=0,saved=0,failed=0;
        var timing=navigation.Timing;
        using var profile=new BakeProfile(ProfileFolder(),count,queue.Length,config);
        Running=true; stopping=false; scan.Enabled=run.Enabled=workers.Enabled=upgrade.Enabled=false; stop.Enabled=true;
        var tabs=(TabControl)Parent!.Parent!;
        tabs.Selecting+=Stay;
        var activeJobs=new Dictionary<int,(double Estimate,System.Diagnostics.Stopwatch Watch)>();
        var weights=queue.Select(q=>BakeTime.Weight(q.item.File)).ToArray();
        clock.BeginParallel(()=>BakeTime.ParallelRemaining(count,activeJobs.Values.Select(a=>Math.Max(0,a.Estimate-a.Watch.Elapsed.TotalSeconds)),stopping?Enumerable.Empty<double>():queue.Skip(next).Select((q,i)=>timing.Estimate(q.item.File,weights[next+i],config))));
        void Update()
        {
            status.Text=$"{progress.Value} / {queue.Length} · {active} active · {saved} saved · {failed} failed";
            clock.RefreshEstimate();
        }
        async Task Worker()
        {
            while(!stopping && next<queue.Length)
            {
                var (item,index)=queue[next++];
                var row=list.Items[index];
                row.SubItems[2].Text="Baking…";
                var watch=System.Diagnostics.Stopwatch.StartNew();
                double units=BakeTime.Weight(item.File);
                activeJobs[index]=(timing.Estimate(item.File,units,config),watch);
                active++; Update();
                try
                {
                    string result=await Task.Run(()=>Batch.Bake(item,config,profile));
                    row.SubItems[2].Text=result;
                    if(result.StartsWith("Saved")) { saved++; timing.Record(item.File,units,config,watch.Elapsed.TotalSeconds); }
                }
                catch(Exception ex)
                {
                    row.ToolTipText=row.SubItems[2].Text="Failed · "+ex.Message;
                    failed++;
                }
                row.SubItems[2].Text+=$" · {watch.Elapsed.TotalSeconds:0.0} s";
                activeJobs.Remove(index);
                active--; progress.Value++; Update();
            }
        }
        try
        {
            await Task.WhenAll(Enumerable.Range(0,count).Select(_=>Worker()));
            status.Text=$"{(stopping?"Stopped":"Finished")} · {saved} saved · {failed} failed · Scan again to resume.";
        }
        finally { profile.Write("","BATCH_END",0,$"stopped={stopping}; saved={saved}; failed={failed}; processed={progress.Value}"); if(profile.Error!=null) status.Text+=" · Profile error: "+profile.Error; else status.Text+=" · Profile saved"; clock.End(stopping?"Stopped":"Finished"); tabs.Selecting-=Stay; Running=false; scan.Enabled=workers.Enabled=upgrade.Enabled=true; stop.Enabled=false; }
        void Stay(object? sender,TabControlCancelEventArgs e) => e.Cancel=e.TabPage!=Parent;
    }
}
