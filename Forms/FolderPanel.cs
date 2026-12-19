using PlayerNavManager.Services;

namespace PlayerNavManager.Forms;

internal sealed class FolderPanel : GroupBox
{
    public FolderPanel(FolderDefaults current, Func<string> addon, Action<FolderDefaults> apply)
    {
        Text="Default folders";
        Dock=DockStyle.Top;
        AutoSize=true;
        AutoSizeMode=AutoSizeMode.GrowAndShrink;
        Padding=new Padding(10);
        var grid=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, ColumnCount=3, RowCount=4 };
        grid.ColumnStyles.Add(new(SizeType.AutoSize));
        grid.ColumnStyles.Add(new(SizeType.Percent,100));
        grid.ColumnStyles.Add(new(SizeType.AutoSize));
        Controls.Add(grid);
        TextBox Field(int row,string label,string value)
        {
            var box=new TextBox { Text=value, Anchor=AnchorStyles.Left|AnchorStyles.Right };
            var browse=new Button { Text="Browse…", AutoSize=true };
            browse.Click+=(_,_)=>{
                using var dialog=new FolderBrowserDialog {
                    Description="Select "+label, UseDescriptionForTitle=true,
                    SelectedPath=FolderDefaults.Available(box.Text), ShowNewFolderButton=row==1
                };
                if(dialog.ShowDialog(this)==DialogResult.OK) box.Text=dialog.SelectedPath;
            };
            grid.Controls.Add(new Label { Text=label, AutoSize=true, Anchor=AnchorStyles.Left },0,row);
            grid.Controls.Add(box,1,row);
            grid.Controls.Add(browse,2,row);
            return box;
        }
        var obj=Field(0,"OBJ source",current.Obj);
        var output=Field(1,"PNAV output",current.Output);
        var bar=new FlowLayoutPanel { AutoSize=true, Dock=DockStyle.Fill };
        var save=new Button { Text="Save folders", AutoSize=true };
        var data=new Button { Text="Use PlayerNav data folder", AutoSize=true };
        var note=new Label { AutoSize=true, Text="Leave a field blank to use the Windows default." };
        bar.Controls.AddRange([save,data]);
        grid.Controls.Add(bar,1,2);
        grid.Controls.Add(note,1,3);
        grid.SetColumnSpan(note,2);
        obj.TextChanged+=Changed;
        output.TextChanged+=Changed;
        void Changed(object? sender,EventArgs e) => note.Text="Unsaved changes. Click Save folders to apply.";
        data.Click+=(_,_)=>output.Text=Path.Combine(addon().Trim().Trim('"'),"data");
        save.Click+=(_,_)=>{
            try
            {
                var updated=FolderDefaults.Save(FolderDefaults.SettingsFile,obj.Text,output.Text);
                apply(updated);
                obj.Text=updated.Obj;
                output.Text=updated.Output;
                note.Text="Saved. Open and Export will use these folders.";
            }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"Cannot save folders",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        };
    }
}
