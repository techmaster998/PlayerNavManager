using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;
internal sealed class WorldAuditPanel : UserControl
{
    private CancellationTokenSource? pending;
    internal bool Running=>pending!=null;
    public WorldAuditPanel(Func<string> addon,Func<string> output)
    {
        Dock=DockStyle.Fill;
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=1,RowCount=3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var run=new Button { Text="Validate All Zones",AutoSize=true };
        var build=new CheckBox {Text="Precompute gate + endpoint routes",Checked=true,AutoSize=true};
        var stop=new Button {Text="Stop",Enabled=false,AutoSize=true};
        stop.Click+=(_,_)=>pending?.Cancel();
        var buttons=new FlowLayoutPanel { Dock=DockStyle.Fill };
        buttons.Controls.AddRange([run,build,stop]);
        var status=new Label { Dock=DockStyle.Fill,Text="Validate existing meshes and generate fast journey preview indexes. No rebaking." };
        var log=new TextBox { Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
        layout.Controls.Add(buttons,0,0);layout.Controls.Add(status,0,1);layout.Controls.Add(log,0,2);
        Controls.Add(layout);
        run.Click+=async (_,_)=>{
            string root=addon().Trim().Trim('"');
            using var dialog=new SaveFileDialog { Filter="TSV report|*.tsv",FileName="world-connectivity.tsv" };
            // Keep audit reports beside journey diagnostics, not PNAV files.
            // The user can still choose another folder in the save dialog.
            if(Directory.Exists(root))
            {
                try { var dir=Path.Combine(root,"diagnostics");Directory.CreateDirectory(dir);dialog.InitialDirectory=dir; }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
                { status.Text="Diagnostics folder unavailable; choose another report location."; }
            }
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            string folder=output(),report=dialog.FileName;
            run.Enabled=false;build.Enabled=false;stop.Enabled=true;log.Clear();
            bool routes=build.Checked;pending=new CancellationTokenSource();var token=pending.Token;
            var progress=new Progress<string>(s=>{if(!IsDisposed)status.Text=s;});
            try
            {
                var result=await Task.Run(()=>WorldAudit.Run(root,folder,report,progress,routes,token));
                if(!IsDisposed){log.Text=result;status.Text=routes?"Route database build complete. Reload PlayerNav.":"Audit complete.";}
            }
            catch(OperationCanceledException){if(!IsDisposed)status.Text="Cancelled. Previous world index remains active.";}
            catch(Exception ex){if(!IsDisposed){log.Text=ex.Message;status.Text="Audit failed.";}}
            finally{pending.Dispose();pending=null;if(!IsDisposed){run.Enabled=true;build.Enabled=true;stop.Enabled=false;}}
        };
    }
}
