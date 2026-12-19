using PlayerNavManager.Services;
using System.Diagnostics;
using PlayerNavManager.Navigation;

namespace PlayerNavManager.Forms;

internal sealed class NavigationPanel : UserControl
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal FolderDefaults Folders { get; set; } = FolderDefaults.Load(FolderDefaults.SettingsFile);
    private readonly MapView map=new();
    private readonly ComboBox maps=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=230};
    private readonly CheckBox blueprint=new(){Text="Relief",Checked=true,AutoSize=true};
    private readonly CheckBox solid=new(){Text="Solid OBJ",AutoSize=true};
    private readonly ComboBox markers=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=228};
    private readonly Button snapshot=new(){Text="Load snapshot",AutoSize=true};
    private readonly Button center=new(){Text="Recenter",AutoSize=true};
    private string? opened;
    private readonly CheckBox orbit=new(){Text="3D orbit",AutoSize=true};
    private readonly Label controls=new(){AutoSize=true,ForeColor=Color.DimGray,Margin=new Padding(3,6,0,2)};
    private readonly Label info=new(){AutoSize=true,MaximumSize=new Size(252,0)};
    private readonly Label status=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    private readonly Label location=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleRight,AutoEllipsis=true};
    private readonly FlowLayoutPanel side=new(){Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,
        WrapContents=false,Padding=new Padding(12,6,0,8),BackColor=Color.FromArgb(244,247,250)};
    private readonly CheckBox wire=new(){Text="OBJ collision wireframe",AutoSize=true};
    private readonly CheckBox mesh=new(){Text="Walkable surface",AutoSize=true,Checked=true};
    private readonly CheckBox edges=new(){Text="Polygon edges",AutoSize=true,Checked=true};
    private readonly CheckBox isolate=new(){Text="Only the start region",AutoSize=true};
    private readonly CheckBox slice=new(){Text="Z slice",AutoSize=true};
    private readonly CheckBox tint=new(){Text="Color by elevation",Checked=true,AutoSize=true};
    private readonly ComboBox presets=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=229};
    private readonly NumericUpDown band=Number(.1m,100,1,.25m);
    private readonly CheckBox filter=new(){Text="Filter known terrain overlays",AutoSize=true,Checked=true};
    private readonly CheckBox detail=new(){Text="Experimental terrain detail (v2)",AutoSize=true};
    private readonly CheckBox flip=new(){Text="Reverse face winding",AutoSize=true};
    private readonly NumericUpDown level=Number(-100000,100000,0,.5m);
    private readonly NumericUpDown cell=Number(.1m,2,.3m,.05m);
    private readonly NumericUpDown radius=Number(.1m,5,.6m,.1m);
    private readonly NumericUpDown height=Number(.5m,6,1.8m,.1m);
    private readonly NumericUpDown climb=Number(0,3,.5m,.1m);
    private readonly NumericUpDown slope=Number(1,85,45,1);
    private readonly Button bake=new(){Text="Bake again",AutoSize=true};
    private readonly Button save=new(){Text="Export .pnav",AutoSize=true};
    private Source? source;
    private Surface? surface;
    private string name="";
    private bool busy;
    internal readonly BakeTime Timing=new();
    private readonly BakeClock clock=new();
    internal bool Busy => busy;
    internal Settings BakeSettings() => new((float)cell.Value,(float)radius.Value,(float)height.Value,
        (float)climb.Value,(float)slope.Value,flip.Checked,filter.Checked,detail.Checked);
    private static NumericUpDown Number(decimal lo,decimal hi,decimal value,decimal step)=>
        new(){Minimum=lo,Maximum=hi,Increment=step,DecimalPlaces=step<1?2:0,Value=value,Width=83};
    private void Heading(string title)
    {
        side.Controls.Add(new Label{Text=title,Font=new Font(Font,FontStyle.Bold),AutoSize=true,
            ForeColor=Color.FromArgb(23,82,122),Margin=new Padding(3,12,0,6)});
    }
    private void Row(params Control[] controls)
    {
        var panel=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=Padding.Empty};
        panel.Controls.AddRange(controls);side.Controls.Add(panel);
    }
    private void Field(string caption,NumericUpDown value)=>Row(
        new Label{Text=caption,Width=139,Height=value.Height,TextAlign=ContentAlignment.MiddleLeft},value);

    public NavigationPanel()
    {
        Dock=DockStyle.Fill;
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=3,Padding=new Padding(6)};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,292));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,39));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(clock,1,2);
        grid.Controls.Add(side,0,0);grid.SetRowSpan(side,3);
        grid.Controls.Add(map,1,0);
        var bar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,54));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,46));
        bar.Controls.Add(status,0,0);bar.Controls.Add(location,1,0);grid.Controls.Add(bar,1,1);
        Controls.Add(grid);
        var open=new Button{Text="Open OBJ / PNAV",AutoSize=true};
        var demo=new Button{Text="Demo",AutoSize=true};
        var fit=new Button{Text="Fit map",AutoSize=true};
        var clear=new Button{Text="Clear route",AutoSize=true};
        Heading("Zone geometry"); Row(open,demo); side.Controls.Add(info);
        Heading("Map and view");
        side.Controls.Add(maps);
        Row(orbit,blueprint,solid);
        Row(fit,clear);
        blueprint.Enabled=solid.Enabled=false;
        blueprint.CheckedChanged+=(_,_)=>Layers();
        solid.CheckedChanged+=(_,_)=>{ if(solid.Checked) wire.Checked=false; Layers(); };
        wire.CheckedChanged+=(_,_)=>{ if(wire.Checked) solid.Checked=false; };
        Row(snapshot,center);
        side.Controls.Add(markers);
        markers.Enabled=center.Enabled=false;
        snapshot.Click+=(_,_)=>ReadPoints();
        center.Click+=(_,_)=>CenterMarker();
        markers.SelectionChangeCommitted+=(_,_)=>CenterMarker();
        maps.SelectionChangeCommitted+=(_,_)=>{
            map.Selection=(maps.SelectedItem as MapChoice)?.Ids;
            slice.Checked=false;isolate.Checked=false;wire.Checked=false;
            map.ClearRoute();Layers();map.Fit();
        };
        orbit.CheckedChanged+=(_,_)=>{ map.ThreeD=orbit.Checked;edges.Checked=!orbit.Checked; Layers();map.Fit(); };
        Heading("Layers");
        foreach(var item in new[]{mesh,edges,wire,isolate,tint}) side.Controls.Add(item);
        slice.AutoSize=false;slice.Width=139;slice.Height=level.Height;level.Enabled=false;
        side.Controls.Add(presets);
        Row(slice,level); Field("Slice width  ±",band); 
        presets.SelectionChangeCommitted+=(_,_)=>{
            if(presets.SelectedIndex<1){slice.Checked=false;map.Fit();return;}
            int index=presets.SelectedIndex;
            level.Value=(decimal)peaks[index-1];slice.Checked=true;
            presets.SelectedIndex=index;map.Fit();
        };
        side.Controls.Add(controls);
        controls.Text="Wheel to zoom · Right-drag to pan\nLeft-click twice to preview a route.";
        Heading("Bake settings");
        Field("Cell size",cell);Field("Agent radius",radius);Field("Agent height",height);
        Field("Max step",climb);Field("Slope limit (°)",slope);
        side.Controls.Add(filter);side.Controls.Add(flip);side.Controls.Add(detail); Row(bake,save);
        side.Controls.Add(new Label{Text="Settings apply on bake. Export saves the last successful mesh.",
            MaximumSize=new Size(240,0),AutoSize=true,ForeColor=Color.DimGray});
        foreach(var item in new[]{mesh,edges,wire,isolate,tint,slice}) item.CheckedChanged+=(_,_)=>Layers();
        level.ValueChanged+=(_,_)=>{presets.SelectedIndex=-1;Layers();};
        band.ValueChanged+=(_,_)=>Layers();
        map.Message+=s=>status.Text=s;
        map.LocationText+=s=>location.Text=s;
        fit.Click+=(_,_)=>map.Fit();clear.Click+=(_,_)=>map.ClearRoute();
        open.Click+=async (_,_)=>{
            using var dialog=new OpenFileDialog{InitialDirectory=FolderDefaults.Available(Folders.Obj),
                RestoreDirectory=true, Filter="Zone geometry|*.obj;*.pnav|Wavefront OBJ|*.obj|Navigation cache|*.pnav"};
            if(dialog.ShowDialog(this)==DialogResult.OK) await LoadMap(dialog.FileName);
        };
        demo.Click+=async (_,_)=>await LoadMap(null);
        orbit.Checked=true;
        bake.Click+=async (_,_)=>await LoadMap(opened,source);
        save.Click+=(_,_)=>Export();
        Load+=async (_,_)=>{if(surface==null) await LoadMap(null);};
    }
    private float[] peaks=[];
    private void Layers()
    {
        controls.Text=orbit.Checked ? "Right-drag to orbit · Middle-drag to pan\nShift + wheel for fine zoom · Click to route"
            : "Wheel to zoom · Right-drag to pan\nLeft-click twice to preview a route.";
        blueprint.Enabled=orbit.Checked;
        solid.Enabled=orbit.Checked && source!=null;
        map.Blueprint=orbit.Checked && blueprint.Checked;
        map.Solid=orbit.Checked && solid.Checked && source!=null;
        tint.Enabled=!map.Blueprint;
        level.Enabled=band.Enabled=slice.Checked;
        if(!slice.Checked && presets.Items.Count>0)presets.SelectedIndex=0;
        map.Tint=tint.Checked;map.Band=(float)band.Value;
        map.Level=slice.Checked?(float)level.Value:null;
        map.ShowMesh=mesh.Checked;map.ShowSource=wire.Checked;map.ShowEdges=edges.Checked;
        map.Isolate=isolate.Checked;
        map.Redraw();
    }
    private async Task LoadMap(string? file,Source? existing=null)
    {
        if(busy)return;
        busy=true;side.Enabled=false;UseWaitCursor=true;
        var config=BakeSettings();
        status.Text="Preparing local geometry…";
        bool timed=file!=null && !Path.GetExtension(file).Equals(".pnav",StringComparison.OrdinalIgnoreCase);
        double units=timed?BakeTime.Weight(file!):0;
        if(timed) { clock.Begin();clock.Next(Timing.Estimate(file!,units,config)); }
        else clock.Text="";
        string outcome="Failed";
        try
        {
            var timer=Stopwatch.StartNew();
            var result=await Task.Run(()=>
            {
                Source? input;
                Surface output;
                string? note=null;
                if(file!=null && Path.GetExtension(file).Equals(".pnav",StringComparison.OrdinalIgnoreCase))
                {
                    using var stream=File.OpenRead(file);
                    input=null;output=Cache.Read(stream);
                }
                else if(file!=null) (input,output,note)=PreviewCache.Open(file,config,existing!=null);
                else
                {
                    input=existing??Source.Demo();
                    output=Baker.Build(input,config);
                }
                using var measure=new MemoryStream();
                Cache.Write(measure,output);
                byte[]? ids=null;
                if(input==null && file!=null && File.Exists(file+".maps"))
                {
                    try { ids=MapChoice.Read(file+".maps",measure,output.Polygons.Length); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                    if(ids==null) note="Map index unavailable or stale. Run //pn maps again.";
                }
                return (input,output,measure.Length,choices:MapChoice.Build(output,ids),note);
            });
            if(IsDisposed)return;
            if(timed)
            {
                bool cached=result.note=="Loaded from cache";
                outcome=cached?"Loaded from cache":"Bake complete";
                if(!cached) Timing.Record(file!,units,config,clock.ActiveSeconds());
            }
            source=result.input; surface=result.output;
            if(existing==null) opened=file;
            markers.Items.Clear();map.Landmarks=[];map.Selected=null;
            markers.Enabled=center.Enabled=solid.Checked=false;
            name=source?.Name??Path.GetFileName(file)!;
            info.Text=$"{name}\n"+(source==null?"":$"{source.Faces.Length/3:N0} source triangles\n")+
                $"{surface.Polygons.Length:N0} polygons   ·   {result.Length/1024.0:N1} KiB\n"+
                $"Z {surface.Vertices.Min(v=>v.Z):F1} to {surface.Vertices.Max(v=>v.Z):F1}   ·   {timer.Elapsed.TotalSeconds:F2} s";
            info.Text+=$"\nPNAV v{(surface.Detail==null?1:2)}";
            if(surface.BakeResolution is { } res)
            {
                bool adjusted=res.Cell>config.Cell || res.Vertical>.1f;
                info.Text+=$"\n{(adjusted?"Auto-fit":"Baked")}   XY {res.Cell:F2}   Z {res.Vertical:F2}";
            }
            if(surface.Input is { } used && used!=source)
                info.Text+=$"\nTerrain filtered · {used.Faces.Length/3:N0} triangles used";
            if(result.note!=null) info.Text+="\n"+result.note;
            maps.Items.Clear();
            maps.Items.AddRange(result.choices.ToArray());
            maps.SelectedIndex=0;map.Selection=null;
            peaks=Elevation.Peaks(surface);
            presets.Items.Clear();presets.Items.Add("All elevations");
            foreach(float z in peaks) presets.Items.Add($"Suggested slice   Z {z:F1}");
            presets.SelectedIndex=0;
            slice.Checked=false;isolate.Checked=false;wire.Checked=false;wire.Enabled=source!=null;
            mesh.Checked=true;
            map.SetData(surface,surface.Input);Layers();
        }
        catch(Exception ex)
        {
            outcome="Failed";
            if(!IsDisposed)
            {
                status.Text="Load failed. Previous preview retained.";
                MessageBox.Show(this,ex.Message,"Geometry error",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        finally
        {
            if(timed && !IsDisposed) clock.End(outcome);
            busy=false;
            if(!IsDisposed) { side.Enabled=true;bake.Enabled=source!=null;save.Enabled=surface!=null;UseWaitCursor=false; }
        }
    }
    private void CenterMarker()
    {
        if(markers.SelectedItem is not Landmark p) return;
        map.CenterPoint(p);
        var hit=surface==null ? (-1,float.NaN) : Elevation.Nearest(surface,p.Position);
        status.Text=$"{p.Name} Z {p.Position.Z:F2} | mesh {hit.Item2:F2} | delta {Math.Abs(p.Position.Z-hit.Item2):F2}";
        if(surface!=null) location.Text=$"X {p.Position.X:F2} Y {p.Position.Y:F2} | poly {hit.Item1}";
    }
    private void ReadPoints()
    {
        try
        {
            int zone=Batch.Match(Path.GetFileNameWithoutExtension(name));
            if(zone==0) throw new InvalidDataException("Open a known zone OBJ or PNAV first.");
            string filename=zone+".points.tsv";
            string? input=new[]{Folders.Output,Path.GetDirectoryName(opened)}
                .Where(d=>!string.IsNullOrWhiteSpace(d)).Select(d=>Path.Combine(d!,filename))
                .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if(input==null) throw new FileNotFoundException($"Run //pn snapshot in zone {zone}. Check PNAV output for {filename}.");
            var points=Landmark.Read(input,zone);
            markers.Items.Clear();markers.Items.AddRange(points);markers.SelectedIndex=0;
            map.Landmarks=points;
            markers.Enabled=center.Enabled=true;
            maps.SelectedIndex=0;map.Selection=null;slice.Checked=false;isolate.Checked=false;
            map.Fit();CenterMarker();
            // Keep the selected marker elevation comparison visible.
        }
        catch(Exception ex){ MessageBox.Show(this,ex.Message,"Snapshot"); }
    }
    private void Export()
    {
        if(surface==null)return;
        using var dialog=new SaveFileDialog{InitialDirectory=FolderDefaults.Available(Folders.Output),
            RestoreDirectory=true, OverwritePrompt=true, Filter="Navigation cache|*.pnav",DefaultExt="pnav",
            FileName=Batch.Suggest(name)};
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            if(!Path.GetExtension(dialog.FileName).Equals(".pnav",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose a .pnav file.");
            using var buffer=new MemoryStream();
            Cache.Write(buffer,surface);buffer.Position=0;Cache.Read(buffer);
            if(buffer.Length>(surface.Detail==null?2_000_000:64_000_000)) throw new InvalidDataException("Exceeds addon size limit.");
            File.WriteAllBytes(dialog.FileName,buffer.ToArray());
            status.Text=$"Exported {buffer.Length:N0} bytes.";
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Export failed");}
    }
}
