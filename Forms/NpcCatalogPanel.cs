using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;

internal sealed class NpcCatalogPanel : UserControl
{
    private readonly Func<string> addon;
    private readonly DataGridView table=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect};
    private readonly Label status=new(){Dock=DockStyle.Fill,Text="Import PlayerNav zone snapshots to build the offline NPC catalog."};
    private NpcCatalog.Entry[] entries=[];
    public NpcCatalogPanel(Func<string> addon)
    {
        this.addon=addon;Dock=DockStyle.Fill;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new(12),ColumnCount=1,RowCount=3};
        layout.RowStyles.Add(new(SizeType.Absolute,42));layout.RowStyles.Add(new(SizeType.Absolute,42));layout.RowStyles.Add(new(SizeType.Percent,100));
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill};
        var import=new Button{Text="Import zone snapshots",AutoSize=true};
        var refresh=new Button{Text="Reload catalog",AutoSize=true};
        actions.Controls.AddRange([import,refresh]);
        layout.Controls.Add(actions,0,0);layout.Controls.Add(status,0,1);layout.Controls.Add(table,0,2);
        table.Columns.Add("zone","Zone");table.Columns.Add("name","NPC");table.Columns.Add("position","Position");table.Columns.Add("source","Evidence");
        Controls.Add(layout);
        import.Click+=(_,_)=>Import();
        refresh.Click+=(_,_)=>Reload();
        Reload();
    }
    private void Import()
    {
        try
        {
            string root=addon();
            string data=Path.Combine(root,"data");
            entries=NpcCatalog.ImportSnapshots(data);
            string output=Path.Combine(data,"npc-catalog.tsv");
            NpcCatalog.Write(output,entries);
            Reload();
            status.Text=$"Imported {entries.Length} unique NPC observations from zone snapshots. This catalog grows as more zones are captured.";
        }
        catch(Exception ex){status.Text="NPC catalog import failed: "+ex.Message;}
    }
    private void Reload()
    {
        try
        {
            string file=Path.Combine(addon(),"data","npc-catalog.tsv");
            entries=File.Exists(file)?NpcCatalog.Read(file):[];
            table.Rows.Clear();
            foreach(var e in entries)table.Rows.Add(e.Zone,e.Name,$"{e.Point.X:F1}, {e.Point.Y:F1}, {e.Point.Z:F1}","Snapshot");
            status.Text=$"{entries.Length} cataloged NPC positions. Import snapshots after visiting additional zones.";
        }
        catch(Exception ex){entries=[];table.Rows.Clear();status.Text="NPC catalog unavailable: "+ex.Message;}
    }
}
