using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;
internal sealed class TransportationSimulatorDialog : Form
{
    internal TransportationSimulatorDialog(TransportationBake.Graph graph,TransportationLocation[] locations)
    {
        Text="Offline transportation simulator";ClientSize=new Size(820,550);StartPosition=FormStartPosition.CenterParent;
        var rows=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new(12),ColumnCount=1,RowCount=4};
        rows.RowStyles.Add(new(SizeType.Absolute,40));rows.RowStyles.Add(new(SizeType.Absolute,40));rows.RowStyles.Add(new(SizeType.Absolute,30));rows.RowStyles.Add(new(SizeType.Percent,100));
        var inputs=new FlowLayoutPanel{Dock=DockStyle.Fill};var config=new FlowLayoutPanel{Dock=DockStyle.Fill};
        var found=locations.Where(p=>graph.Nodes.ContainsKey(p.Id)).OrderBy(p=>p.Name).ToArray();
        var start=new ComboBox{Width=330,DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="Name"};
        var goal=new ComboBox{Width=330,DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="Name"};
        start.DataSource=found.ToArray();goal.DataSource=found.ToArray();if(found.Length>1)goal.SelectedIndex=1;
        inputs.Controls.AddRange([new Label{Text="From",AutoSize=true},start,new Label{Text="To",AutoSize=true},goal]);
        var gil=new NumericUpDown{Maximum=10000000,Value=5000,Width=90};var tabs=new NumericUpDown{Maximum=10000000,Value=50,Width=75};
        var profile=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=170};
        profile.Items.AddRange(["All unlocked","All unlocked + discount","None unlocked"]);profile.SelectedIndex=0;
        var run=new Button{Text="Compare routes",AutoSize=true};
        config.Controls.AddRange([new Label{Text="Gil cap",AutoSize=true},gil,new Label{Text="Tabs cap",AutoSize=true},tabs,profile,run]);
        var note=new Label{Text="Synthetic unlock profile; walking speed 4.5 y/s; not an in-game quote.",Dock=DockStyle.Fill};
        var text=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
        rows.Controls.Add(inputs,0,0);rows.Controls.Add(config,0,1);rows.Controls.Add(note,0,2);rows.Controls.Add(text,0,3);Controls.Add(rows);
        var catalog=locations.ToDictionary(p=>p.Id);
        run.Click+=async (_,_)=>{
            if(start.SelectedItem is not TransportationLocation a||goal.SelectedItem is not TransportationLocation b)return;
            var unlocked=profile.SelectedIndex==2?new HashSet<string>():locations.Select(p=>p.Id).ToHashSet();
            var p=new TransportationSimulation.Profile((int)gil.Value,(int)tabs.Value,profile.SelectedIndex==1,unlocked);
            run.Enabled=false;
            try
            {
                text.Text=await Task.Run(()=>{
                    var output=new List<string>();var watch=System.Diagnostics.Stopwatch.StartNew();
                    string Name(string id)=>catalog.TryGetValue(id,out var loc)?loc.Name:$"Zone {graph.Nodes[id].Zone} ({id})";
                    foreach(string mode in new[]{"fastest","cheapest","balanced"})
                    {
                        var r=TransportationSimulation.Plan(graph,catalog,a.Id,b.Id,p,mode);
                        output.Add(r==null?$"{mode}: no route":$"{mode}: {r.Time:F1}s | {r.Gil} gil | {r.Tabs} tabs | {r.Expanded} labels");
                        if(r!=null)foreach(var e in r.Steps)output.Add($"  {e.Kind}: {Name(e.From)} -> {Name(e.To)}");
                        output.Add("");
                    }
                    output.Add($"Search time (all modes): {watch.Elapsed.TotalMilliseconds:F2} ms. Excludes graph loading.");
                    return string.Join(Environment.NewLine,output);
                });
            }
            catch(Exception e){text.Text=e.Message;}
            finally{if(!IsDisposed)run.Enabled=true;}
        };
    }
}
