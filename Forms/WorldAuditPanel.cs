using PlayerNavManager.Navigation;
namespace PlayerNavManager.Forms;
internal sealed class WorldAuditPanel : UserControl
{
    public WorldAuditPanel(Func<string> addon,Func<string> output)
    {
        Dock=DockStyle.Fill;
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=1,RowCount=3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var run=new Button { Text="Validate All Zones",AutoSize=true };
        var status=new Label { Dock=DockStyle.Fill,Text="Read-only catalog floor and region audit. No rebaking." };
        var log=new TextBox { Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
        layout.Controls.Add(run,0,0);layout.Controls.Add(status,0,1);layout.Controls.Add(log,0,2);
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
            run.Enabled=false;log.Clear();
            var progress=new Progress<string>(s=>{if(!IsDisposed)status.Text=s;});
            try
            {
                var result=await Task.Run(()=>WorldAudit.Run(root,folder,report,progress));
                if(!IsDisposed){log.Text=result;status.Text="Audit complete.";}
            }
            catch(Exception ex){if(!IsDisposed){log.Text=ex.Message;status.Text="Audit failed.";}}
            finally{if(!IsDisposed)run.Enabled=true;}
        };
    }
}
