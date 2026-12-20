using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;

internal sealed class CompressionPanel : UserControl
{
    private readonly TextBox input=new(){Dock=DockStyle.Fill};
    private readonly TextBox output=new(){Dock=DockStyle.Fill};
    private readonly ComboBox profile=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=134};
    private readonly Label status=new(){Dock=DockStyle.Fill,AutoEllipsis=true};
    private readonly ListView list=new(){Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,GridLines=true};
    private readonly Button stop=new(){Text="Stop",AutoSize=true,Enabled=false};
    private readonly List<Control> locked=[];
    private CancellationTokenSource? cancellation;
    private long sourceBytes,rawBytes,fastBytes,compactBytes,outputBytes;
    private int files,errors,total;
    private readonly ProgressBar meter=new(){Dock=DockStyle.Fill};
    internal bool Running=>cancellation!=null;
    internal CompressionPanel(Func<string> sourceDefault)
    {
        Dock=DockStyle.Fill;
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(14)};
        foreach(int h in new[]{32,32,42,42,32,18}) grid.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var source=sourceDefault();
        if(Directory.Exists(source))
        {
            input.Text=source;
            output.Text=Path.TrimEndingDirectorySeparator(source)+"-optimized";
        }
        Control PathRow(string label,TextBox box)
        {
            var row=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1};
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,92));
            row.Controls.Add(new Label{Text=label,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);
            row.Controls.Add(box,1,0);
            var browse=new Button{Text="Browse…",Dock=DockStyle.Fill};
            browse.Click+=(_,_)=>{
                using var picker=new FolderBrowserDialog{Description=label,SelectedPath=Directory.Exists(box.Text)?box.Text:""};
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                box.Text=picker.SelectedPath;
                if(box==input && string.IsNullOrWhiteSpace(output.Text)) output.Text=Path.TrimEndingDirectorySeparator(box.Text)+"-optimized";
            };
            row.Controls.Add(browse,2,0);locked.Add(box);locked.Add(browse);return row;
        }
        grid.Controls.Add(PathRow("Source meshes",input),0,0);
        grid.Controls.Add(PathRow("Destination",output),0,1);
        var controls=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true};
        profile.Items.AddRange(Enum.GetNames<CompressionProfile>());profile.SelectedIndex=0;
        controls.Controls.Add(new Label{Text="Profile",AutoSize=true,Margin=new Padding(3,10,3,0)});
        controls.Controls.Add(profile);locked.Add(profile);
        void Add(string label,CompressionOperation operation)
        {
            var button=new Button{Text=label,AutoSize=true};
            button.Click+=async (_,_)=>await Run(operation);
            controls.Controls.Add(button);locked.Add(button);
        }
        Add("Analyze",CompressionOperation.Analyze);
        Add("Benchmark",CompressionOperation.Benchmark);
        Add("Compress / Resume",CompressionOperation.Compress);
        Add("Decompress",CompressionOperation.Decompress);
        Add("Verify",CompressionOperation.Verify);
        controls.Controls.Add(stop);
        stop.Click+=(_,_)=>{cancellation?.Cancel();stop.Enabled=false;status.Text="Stopping after the active block or file…";};
        var reports=new Button{Text="Reports",AutoSize=true};
        reports.Click+=(_,_)=>{
            try {Directory.CreateDirectory(CompressionBatch.Reports);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(CompressionBatch.Reports){UseShellExecute=true});}
            catch(Exception ex){status.Text=ex.Message;}
        };
        controls.Controls.Add(reports);
        grid.Controls.Add(controls,0,2);
        grid.Controls.Add(new Label{Text="Lossless. Fast favors loading speed; Compact favors storage. Originals are never overwritten. Verify compares with Destination (clear it to validate Source only). Benchmark timings are Manager-side, not in-game.",
            Dock=DockStyle.Fill},0,3);
        grid.Controls.Add(status,0,4);
        foreach(var c in new[]{("File",220),("Source",92),("Raw",92),("Fast",92),("Compact",92),("Output",92),("Result",300)})
            list.Columns.Add(c.Item1,c.Item2);
        grid.Controls.Add(meter,0,5);
        grid.Controls.Add(list,0,6);
        Controls.Add(grid);
        status.Text="Choose the PNAV data folder and a separate destination. Analyze and Benchmark write only reports.";
    }
    private static string Size(long n)=>n<0?"—":n.ToString("N0");
    private static string MB(long n)=>(n/1_000_000d).ToString("N1")+" MB";
    private void Row(CompressionResult r)
    {
        if(IsDisposed) return;
        files++;if(r.Status.StartsWith("ERROR:",StringComparison.Ordinal)) errors++;
        sourceBytes+=r.Source;rawBytes+=r.Raw;fastBytes+=Math.Max(0,r.Fast);compactBytes+=Math.Max(0,r.Compact);outputBytes+=Math.Max(0,r.Output);
        var row=new ListViewItem([r.File,Size(r.Source),Size(r.Raw),Size(r.Fast),Size(r.Compact),Size(r.Output),r.Status]);
        if(r.Status.StartsWith("ERROR:",StringComparison.Ordinal)) row.ForeColor=Color.Firebrick;
        list.Items.Add(row);row.EnsureVisible();
        meter.Value=Math.Min(meter.Maximum,files);
        status.Text=$"{files}/{total} processed · {errors} errors · source {MB(sourceBytes)} · raw {MB(rawBytes)}"+
            (fastBytes>0?$" · Fast {MB(fastBytes)} · Compact {MB(compactBytes)}":"")+
            (outputBytes>0?$" · output {MB(outputBytes)}":"");
    }
    private async Task Run(CompressionOperation operation)
    {
        if(Running) return;
        var from=input.Text.Trim();var to=output.Text.Trim();
        if(operation is CompressionOperation.Compress or CompressionOperation.Decompress)
        {
            try {CompressionBatch.ValidateFolders(from,to);}
            catch(Exception ex){status.Text=ex.Message;return;}
            if(MessageBox.Show(this,$"{operation} to {to}? Existing files will be verified, never replaced. The source stays untouched.",
                "Separate batch conversion",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK) return;
        }
        var mode=(CompressionProfile)profile.SelectedIndex;
        list.Items.Clear();sourceBytes=rawBytes=fastBytes=compactBytes=outputBytes=0;files=errors=0;
        try
        {
            total=Directory.EnumerateFiles(from).Count(f=>Path.GetExtension(f).Equals(".pnav",StringComparison.OrdinalIgnoreCase)
                || ((operation is CompressionOperation.Compress or CompressionOperation.Decompress or CompressionOperation.Verify)
                    && (f.EndsWith(".pnav.maps",StringComparison.OrdinalIgnoreCase)||f.EndsWith(".points.tsv",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(f).Equals("world-index.tsv",StringComparison.OrdinalIgnoreCase))));
        }
        catch(Exception ex){status.Text=ex.Message;return;}
        meter.Maximum=Math.Max(1,total);meter.Value=0;
        cancellation=new CancellationTokenSource();var token=cancellation.Token;
        foreach(var control in locked) control.Enabled=false;
        stop.Enabled=true;status.Text="Starting…";
        try
        {
            var progress=new Progress<CompressionResult>(Row);
            var result=await Task.Run(()=>CompressionBatch.Run(from,to,operation,mode,progress,token));
            var failure=result.Count(r=>r.Status.StartsWith("ERROR:",StringComparison.Ordinal));
            long original=result.Sum(r=>r.Raw);
            long compressed=result.Where(r=>r.Output>=0).Sum(r=>r.Output);
            long fastTotal=result.Where(r=>r.Fast>=0).Sum(r=>r.Fast);
            long compactTotal=result.Where(r=>r.Compact>=0).Sum(r=>r.Compact);
            string Savings(long n)=>original>0?$"{MB(n)} ({100d*(1-n/(double)original):F1}% saved)":MB(n);
            status.Text=$"{operation} finished · {result.Length} entries · {failure} errors · raw {MB(original)}"+
                (operation==CompressionOperation.Benchmark?$" · Fast {Savings(fastTotal)} · Compact {Savings(compactTotal)}":
                 compressed>0&&failure==0?$" · Output {Savings(compressed)}":"") + " · Reports";
            meter.Value=meter.Maximum;
        }
        catch(OperationCanceledException){status.Text="Stopped. Completed files are verified; rerun the same operation to resume.";}
        catch(Exception ex){status.Text=ex.Message;}
        finally
        {
            cancellation.Dispose();cancellation=null;
            foreach(var control in locked) control.Enabled=true;
            stop.Enabled=false;
        }
    }
}
