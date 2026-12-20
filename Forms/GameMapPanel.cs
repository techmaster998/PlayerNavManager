using PlayerNavManager.Navigation;

namespace PlayerNavManager.Forms;

internal sealed class GameMapPanel:UserControl
{
    private readonly Func<string> addon;
    private readonly TextBox game=new(){Dock=DockStyle.Fill};
    private readonly TextBox filter=new(){Dock=DockStyle.Fill};
    private readonly Label destination=new(){Dock=DockStyle.Fill,AutoEllipsis=true};
    private readonly Label status=new(){Dock=DockStyle.Fill,AutoEllipsis=true};
    private readonly CheckBox refresh=new(){Text="Refresh existing imported images",AutoSize=true};
    private readonly ProgressBar meter=new(){Dock=DockStyle.Fill};
    private readonly ListView list=new(){Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,GridLines=true};
    private readonly Button run=new(){Text="Import maps / Resume",AutoSize=true};
    private readonly Button cancel=new(){Text="Stop",AutoSize=true,Enabled=false};
    private CancellationTokenSource? pending;
    internal bool Running=>pending!=null;

    internal GameMapPanel(Func<string> addonPath)
    {
        addon=addonPath;Dock=DockStyle.Fill;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=8,Padding=new Padding(14)};
        foreach(int h in new[]{48,36,30,36,40,26,30}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.Controls.Add(new Label{Dock=DockStyle.Fill,Text="Import the map images from your own FFXI installation. PlayerNav uses Windower's live map coordinates to draw routes over them. The game files and FFXIDB installation remain untouched."},0,0);
        var source=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=1,ColumnCount=4};
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,130));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));
        source.Controls.Add(new Label{Text="FFXI game folder",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);
        source.Controls.Add(game,1,0);
        var browse=new Button{Text="Browse…",Dock=DockStyle.Fill};
        var detect=new Button{Text="Auto-detect",Dock=DockStyle.Fill};
        source.Controls.Add(browse,2,0);source.Controls.Add(detect,3,0);
        detect.Click+=(_,_)=>Detect();
        browse.Click+=(_,_)=>{
            using var picker=new FolderBrowserDialog{Description="Choose FINAL FANTASY XI (contains FTABLE.DAT and VTABLE.DAT)",SelectedPath=Directory.Exists(game.Text)?game.Text:""};
            if(picker.ShowDialog(this)==DialogResult.OK) game.Text=picker.SelectedPath;
        };
        layout.Controls.Add(source,0,1);layout.Controls.Add(destination,0,2);
        var select=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=1,ColumnCount=3};
        select.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,130));
        select.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        select.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160));
        select.Controls.Add(new Label{Text="Zone IDs (blank = all)",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);
        select.Controls.Add(filter,1,0);
        var pilot=new Button{Text="San d'Oria test zones",Dock=DockStyle.Fill};
        pilot.Click+=(_,_)=>filter.Text="230,231,232";
        select.Controls.Add(pilot,2,0);layout.Controls.Add(select,0,3);
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,WrapContents=false};
        var report=new Button{Text="Reports",AutoSize=true};
        buttons.Controls.AddRange([run,cancel,refresh,report]);
        report.Click+=(_,_)=>{
            try{Directory.CreateDirectory(GameMapImport.Reports);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(GameMapImport.Reports){UseShellExecute=true});}
            catch(Exception ex){status.Text=ex.Message;}
        };
        run.Click+=async(_,_)=>await Execute();
        cancel.Click+=(_,_)=>{pending?.Cancel();cancel.Enabled=false;status.Text="Stopping after current work…";};
        layout.Controls.Add(buttons,0,4);layout.Controls.Add(meter,0,5);
        layout.Controls.Add(status,0,6);
        foreach(var c in new[]{("Zone",65),("Map",65),("DAT ID",85),("Size (px)",95),("Bytes",100),("Result",380)})
            list.Columns.Add(c.Item1,c.Item2);
        layout.Controls.Add(list,0,7);Controls.Add(layout);
        VisibleChanged+=(_,_)=>{if(Visible) ShowDestination();};
        Detect();ShowDestination();
        void Busy(bool busy)
        {
            foreach(var ctl in new Control[]{game,filter,browse,detect,pilot,refresh,run}) ctl.Enabled=!busy;
            cancel.Enabled=busy;
        }
        async Task Execute()
        {
            if(Running)return;
            string location=game.Text.Trim(),target=addon();
            MapFileId[] rows;
            try
            {
                rows=GameMapImport.Select(filter.Text);
                if(!GameMapImport.IsGame(location)) throw new DirectoryNotFoundException("Select the FFXI installation folder.");
                if(!File.Exists(Path.Combine(target,"PlayerNav.lua"))) throw new DirectoryNotFoundException("Set your PlayerNav installation directory on the Installation tab.");
            }
            catch(Exception ex){status.Text=ex.Message;return;}
            if(MessageBox.Show(this,$"Import {rows.Length} local map images to\n{GameMapImport.Cache(target)}?\nThe game DATs are read-only.","Import game maps",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
            list.Items.Clear();meter.Maximum=rows.Length;meter.Value=0;
            pending=new CancellationTokenSource();var token=pending.Token;Busy(true);
            int done=0,failed=0;long bytes=0;
            var progress=new Progress<MapImportResult>(r=>{
                if(IsDisposed)return;
                done++;bytes+=r.Bytes;bool error=r.Status.StartsWith("ERROR:",StringComparison.Ordinal);
                if(error)failed++;
                var item=new ListViewItem([r.Zone.ToString(),r.Map.ToString(),r.FileId.ToString(),r.Size==0?"—":r.Size.ToString(),r.Bytes.ToString("N0"),r.Status]);
                if(error)item.ForeColor=Color.Firebrick;
                list.Items.Add(item);item.EnsureVisible();meter.Value=Math.Min(done,meter.Maximum);
                status.Text=$"{done}/{rows.Length} maps · {failed} errors · {bytes/1_000_000d:N1} MB";
            });
            bool replace=refresh.Checked;
            try
            {
                var results=await Task.Run(()=>GameMapImport.Run(location,target,rows,replace,progress,token));
                int errors=results.Count(r=>r.Status.StartsWith("ERROR:",StringComparison.Ordinal));
                status.Text=$"Finished: {results.Length-errors}/{results.Length} available · {errors} errors · {results.Sum(r=>r.Bytes)/1_000_000d:N1} MB. {GameMapProjection.Count(GameMapImport.Cache(target))} map projections. Reload PlayerNav.";
            }
            catch(OperationCanceledException){status.Text="Stopped. Already imported images stay available; run again to resume.";}
            catch(Exception ex){status.Text=ex.Message;}
            finally{pending.Dispose();pending=null;Busy(false);}
        }
    }
    private void Detect()
    {
        game.Text=GameMapImport.DetectGame();
        status.Text=game.Text.Length>0?"Game installation detected. Choose a zone filter or import all maps.":"Game installation not detected. Browse to FINAL FANTASY XI.";
    }
    private void ShowDestination()
    {
        try{destination.Text="Cache: "+GameMapImport.Cache(addon());}
        catch{destination.Text="Set the PlayerNav installation directory first.";}
    }
}
