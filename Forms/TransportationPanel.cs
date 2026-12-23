using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;

internal sealed class TransportationPanel : UserControl
{
    private CancellationTokenSource? pending;
    internal bool Running=>pending!=null;
    private TransportationLocation[] locations=[];
    private TransportationBake.Graph? graph;
    private readonly ComboBox zones=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=130};
    private readonly TextBox search=new(){Width=200,PlaceholderText="Search locations"};
    private readonly DataGridView table=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect};
    private readonly Panel map=new(){Dock=DockStyle.Fill,BackColor=Color.FromArgb(20,30,44)};
    private readonly Label status=new(){Dock=DockStyle.Fill,Text="Generate from existing PNAVs; no rebake required."};
    public TransportationPanel(Func<string> addon,Func<string> output)
    {
        Dock=DockStyle.Fill;
        var rows=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new(12),ColumnCount=1,RowCount=3};
        rows.RowStyles.Add(new(SizeType.Absolute,44));rows.RowStyles.Add(new(SizeType.Absolute,44));rows.RowStyles.Add(new(SizeType.Percent,100));
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill};
        var load=new Button{Text="Load Manager catalog / graph",AutoSize=true};
        var import=new Button{Text="Import addon catalog",AutoSize=true};
        var providers=new Button{Text="Inspect provider catalog",AutoSize=true};
        var importProviders=new Button{Text="Import provider dataset",AutoSize=true};
        var snapshots=new Button{Text="Import NPC snapshots",AutoSize=true};
        var build=new Button{Text="Build transportation graph",AutoSize=true};
        var cancel=new Button{Text="Cancel",AutoSize=true,Enabled=false};
        var simulate=new Button{Text="Offline simulator",AutoSize=true};
        simulate.Click+=(_,_)=>{if(graph==null){status.Text="Load or build the graph first.";return;}using var dialog=new TransportationSimulatorDialog(graph,locations);dialog.ShowDialog(this);};
        actions.Controls.AddRange([load,import,providers,importProviders,snapshots,build,cancel,simulate,zones,search]);rows.Controls.Add(actions,0,0);rows.Controls.Add(status,0,1);
        var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Vertical};
        split.Panel1.Controls.Add(table);split.Panel2.Controls.Add(map);rows.Controls.Add(split,0,2);
        table.Columns.Add("name","Location");table.Columns.Add("id","ID");table.Columns.Add("status","Mesh status");table.Columns.Add("source","Coordinate source");
        Controls.Add(rows);
        void Reload()
        {
            string root=addon();locations=TransportationCatalog.Read(CatalogPath());
            string path=Path.Combine(root,"data","transport-network.tsv");graph=File.Exists(path)?TransportationBake.ReadGraph(path):null;
            zones.Items.Clear();zones.Items.Add("All zones");foreach(int z in locations.Select(p=>p.Zone).Distinct().Order())zones.Items.Add(z);
            zones.SelectedIndex=0;RefreshRows();status.Text=$"{locations.Length} locations; {locations.Count(p=>graph?.Nodes.ContainsKey(p.Id)==true)} attached to mesh.";
        }
        load.Click+=(_,_)=>{try{Reload();}catch(Exception ex){status.Text=ex.Message;}};
        providers.Click+=(_,_)=>{try{var records=TransportationProviderCatalog.Read(ProviderCatalogPath());status.Text=$"{records.Length} general provider records. Candidate evidence is separate; no provider edges are generated yet.";}catch(Exception ex){status.Text="Provider catalog: "+ex.Message;}};
        importProviders.Click+=(_,_)=>{using var dialog=new OpenFileDialog{Title="Import PNPROV1 provider dataset",Filter="Provider catalog (*.tsv)|*.tsv|All files (*.*)|*.*"};if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{_=TransportationProviderCatalog.Read(dialog.FileName);string target=ProviderCatalogPath(),temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";try{Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(dialog.FileName,temp,true);_=TransportationProviderCatalog.Read(temp);File.Move(temp,target,true);}finally{if(File.Exists(temp))File.Delete(temp);}status.Text="Imported and validated the PNPROV1 provider dataset. Candidate records remain candidates until separately verified.";}catch(Exception ex){status.Text="Provider dataset import failed: "+ex.Message;}};
        snapshots.Click+=(_,_)=>{using var dialog=new OpenFileDialog{Title="Import observed NPC snapshot",Filter="NPC snapshot (*.tsv)|*.tsv|All files (*.*)|*.*"};if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{int count=TransportationProviderCatalog.ImportSnapshots(dialog.FileName,ObservedNpcPath());status.Text=$"Imported {count} timestamped NPC observations. These do not guarantee permanent spawn availability.";}catch(Exception ex){status.Text="NPC snapshot import failed: "+ex.Message;}};
        import.Click+=(_,_)=>{
            try {
                string source=Path.Combine(addon(),"modules","transport-locations.tsv");
                if(!File.Exists(source)){status.Text="No PlayerNav transport-locations.tsv was found to import.";return;}
                _=TransportationCatalog.Read(source);
                string target=CatalogPath();Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{File.Copy(source,temp,true);File.Move(temp,target,true);}finally{if(File.Exists(temp))File.Delete(temp);}
                Reload();status.Text="Imported and validated the installed PlayerNav catalog into the Manager-owned source catalog.";
            } catch(Exception ex){status.Text="Import failed: "+ex.Message;}
        };
        zones.SelectedIndexChanged+=(_,_)=>RefreshRows();search.TextChanged+=(_,_)=>RefreshRows();
        table.SelectionChanged+=(_,_)=>map.Invalidate();
        map.Paint+=(_,e)=>DrawMap(e.Graphics);
        cancel.Click+=(_,_)=>pending?.Cancel();
        build.Click+=async (_,_)=>{
            string root=addon(),folder=output();if(!Directory.Exists(folder))folder=Path.Combine(root,"data");
            pending=new();var token=pending.Token;load.Enabled=build.Enabled=false;cancel.Enabled=true;
            try
            {
                var progress=new Progress<string>(s=>status.Text=s);
                string result=await Task.Run(()=>TransportationBake.Build(root,folder,CatalogPath(),progress,token));
                Reload();status.Text=result;
            }
            catch(OperationCanceledException){status.Text="Cancelled. Previous graph retained.";}
            catch(Exception ex){status.Text=ex.Message;}
            finally{pending.Dispose();pending=null;load.Enabled=build.Enabled=true;cancel.Enabled=false;}
        };
    }
    private static string CatalogPath()=>Path.Combine(AppContext.BaseDirectory,"Catalogs","transport-locations.tsv");
    private static string ProviderCatalogPath()=>Path.Combine(AppContext.BaseDirectory,"Catalogs","transport-providers.tsv");
    private static string ObservedNpcPath()=>Path.Combine(AppContext.BaseDirectory,"Catalogs","observed-npcs.tsv");
    private void RefreshRows()
    {
        table.Rows.Clear();
        foreach(var p in locations.Where(p=>(zones.SelectedItem is not int z||z==p.Zone)&&
            (p.Name.Contains(search.Text,StringComparison.OrdinalIgnoreCase)||p.Id.Contains(search.Text,StringComparison.OrdinalIgnoreCase))))
            table.Rows.Add(p.Name,p.Id,graph?.Nodes.ContainsKey(p.Id)==true?"Attached":"Not verified",p.Source);
        map.Invalidate();
    }
    private void DrawMap(Graphics g)
    {
        if(table.CurrentRow?.Cells[1].Value is not string id)return;
        var selected=locations.FirstOrDefault(p=>p.Id==id);if(selected==null)return;
        var points=locations.Where(p=>p.Zone==selected.Zone).ToArray();
        var nodes=graph?.Nodes.Values.Where(n=>n.Zone==selected.Zone).ToArray()??[];
        var all=points.Select(p=>p.Candidate).Concat(nodes.Select(n=>n.Point)).ToArray();
        float minX=all.Min(p=>p.X),maxX=all.Max(p=>p.X),minY=all.Min(p=>p.Y),maxY=all.Max(p=>p.Y);
        float scale=Math.Min(Math.Max(1,map.Width-50)/Math.Max(1,maxX-minX),Math.Max(1,map.Height-80)/Math.Max(1,maxY-minY));
        PointF Project(System.Numerics.Vector3 p)=>new(25+(p.X-minX)*scale,40+(maxY-p.Y)*scale);
        using var font=new Font(Font.FontFamily,10);using var text=new SolidBrush(Color.WhiteSmoke);using var line=new Pen(Color.FromArgb(70,115,155));
        g.DrawString($"Zone {selected.Zone} | endpoint overview (not terrain)",font,text,8,8);
        if(graph!=null)foreach(var edge in graph.Edges.Where(x=>x.Kind=="walk"))
        {
            var a=graph.Nodes[edge.From];var b=graph.Nodes[edge.To];
            if(a.Zone==selected.Zone&&b.Zone==selected.Zone&&(edge.From==id||edge.To==id))g.DrawLine(line,Project(a.Point),Project(b.Point));
        }
        foreach(var n in nodes.Where(n=>n.Kind is "entry" or "exit")){var q=Project(n.Point);g.FillRectangle(Brushes.SlateGray,q.X-2,q.Y-2,4,4);}
        foreach(var p in points)
        {
            var q=Project(graph?.Nodes.GetValueOrDefault(p.Id)?.Point??p.Candidate);
            var brush=p.Id==id?Brushes.Gold:graph?.Nodes.ContainsKey(p.Id)==true?Brushes.DeepSkyBlue:Brushes.Gray;
            g.FillEllipse(brush,q.X-4,q.Y-4,8,8);g.DrawString(p.Id,font,text,q.X+5,q.Y+3);
        }
    }
}
