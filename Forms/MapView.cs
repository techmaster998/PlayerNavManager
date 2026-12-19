using System.Drawing.Drawing2D;
using System.Numerics;
using PlayerNavManager.Navigation;

namespace PlayerNavManager.Forms;

internal sealed class MapView : Control
{
    private readonly Orbit camera=new();
    internal bool ThreeD, Blueprint, Solid;
    internal Landmark[] Landmarks=[];
    internal Landmark? Selected;
    internal void CenterPoint(Landmark point)
    {
        Selected=point;
        if(ThreeD) camera.Focus(point.Position);
        else
        {
            scale=Math.Clamp(Math.Min(Width,Height)/65f,.005f,400);
            ox=Width*.5f-point.Position.X*scale;
            oy=Height*.5f+point.Position.Y*scale;
        }
        Redraw();
    }
    internal HashSet<int>? Selection;
    private bool rotating;
    private Surface? mesh;
    private Source? source;
    private PointF[][] shapes=[];
    private RectangleF bounds;
    private float scale=1, ox, oy;
    private Point? drag;
    private int start=-1, end=-1;
    private Vector3 a,b;
    private List<Vector3> path=[];
    private HashSet<int>? region;
    private Bitmap? background;
    public bool ShowSource, ShowEdges=true, ShowMesh=true, Isolate;
    public float? Level;
    public float Band=1;
    public bool Tint=true;
    private int[] order=[];
    private float low,high;
    private static readonly Color[] palette=[Color.FromArgb(114,91,192),Color.FromArgb(50,130,209),
        Color.FromArgb(26,177,182),Color.FromArgb(234,184,69),Color.FromArgb(239,106,63)];
    private static Color Shade(float fraction)
    {
        float t=Math.Clamp(fraction,0,1)*(palette.Length-1);
        int i=Math.Min((int)t,palette.Length-2);
        var a=palette[i];var b=palette[i+1];t-=i;
        return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
    }
    public event Action<string>? Message;
    public event Action<string>? LocationText;

    public MapView()
    {
        DoubleBuffered=true;
        BackColor=Color.FromArgb(15,24,37);
        Dock=DockStyle.Fill;
        Cursor=Cursors.Cross;
        ResizeRedraw=true;
    }
    public void SetData(Surface m, Source? original)
    {
        mesh=m; source=original;
        shapes=m.Polygons.Select(p=>p.Corners.Select(i=>new PointF(m.Vertices[i].X,-m.Vertices[i].Y)).ToArray()).ToArray();
        bounds=RectangleF.FromLTRB(m.Vertices.Min(v=>v.X),-m.Vertices.Max(v=>v.Y),
            m.Vertices.Max(v=>v.X),-m.Vertices.Min(v=>v.Y));
        ClearRoute(); Fit();
    }
    public void ClearRoute()
    {
        start=end=-1; path.Clear(); region=null;
        Message?.Invoke("Click a floor to set the start.");
        Redraw();
    }
    public void Fit()
    {
        if(mesh==null || Width<50 || Height<50) return;
        if(ThreeD)
        {
            camera.Fit(mesh,Enumerable.Range(0,shapes.Length).Where(VisibleAt),Width,Height);
            Redraw(); return;
        }
        if(Selection!=null || Level!=null || (Isolate && region!=null))
        {
            var visible=Enumerable.Range(0,shapes.Length).Where(VisibleAt).SelectMany(i=>shapes[i]).ToArray();
            if(visible.Length==0) { Message?.Invoke("No polygons in this slice."); return; }
            bounds=RectangleF.FromLTRB(visible.Min(v=>v.X),visible.Min(v=>v.Y),visible.Max(v=>v.X),visible.Max(v=>v.Y));
        }
        else bounds=RectangleF.FromLTRB(mesh.Vertices.Min(v=>v.X),-mesh.Vertices.Max(v=>v.Y),
            mesh.Vertices.Max(v=>v.X),-mesh.Vertices.Min(v=>v.Y));
        scale=Math.Clamp(Math.Min((Width-52)/Math.Max(.01f,bounds.Width),(Height-52)/Math.Max(.01f,bounds.Height)),.005f,400);
        ox=Width/2f-(bounds.Left+bounds.Width/2)*scale;
        oy=Height/2f-(bounds.Top+bounds.Height/2)*scale;
        Redraw();
    }
    public void Redraw()
    {
        background?.Dispose(); background=null; Invalidate();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) background?.Dispose();
        base.Dispose(disposing);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e); Fit(); Redraw();
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        float steps=Math.Clamp(e.Delta/120f,-3f,3f)*((ModifierKeys & Keys.Shift)!=0?.25f:1);
        if(ThreeD)
        {
            camera.Zoom(new Vector2(e.X-Width*.5f,e.Y-Height*.5f),steps);
            Redraw();return;
        }
        float next=Math.Clamp(scale*MathF.Pow(1.08f,steps),.005f,400);
        ox=e.X-(e.X-ox)*next/scale; oy=e.Y-(e.Y-oy)*next/scale;
        scale=next; Redraw();
    }
    protected override void OnMouseUp(MouseEventArgs e) { if(ThreeD && (ShowSource || Solid) && drag!=null) Redraw(); drag=null; rotating=false; Capture=false; Cursor=Cursors.Cross; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(drag is Point last && e.Button!=MouseButtons.None)
        {
            if(rotating)
            {
                camera.Rotate(e.X-last.X,e.Y-last.Y);
            }
            else if(ThreeD) camera.Pan+=new Vector2(e.X-last.X,e.Y-last.Y);
            else { ox+=e.X-last.X; oy+=e.Y-last.Y; }
            drag=e.Location; Redraw(); return;
        }
        if(ThreeD)
        {
            int hit=camera.Pick(e.X,e.Y,out var point);
            LocationText?.Invoke(hit<0?"Right-drag to orbit":$"X {point.X:F2}  Y {point.Y:F2}  Z {point.Z:F2}   Polygon {hit}");
            return;
        }
        float x=(e.X-ox)/scale,y=(oy-e.Y)/scale;
        int id=Hit(x,y);
        LocationText?.Invoke($"X {x:F2}    Y {y:F2}"+(id<0?"":$"    Z ≈ {Elevation.At(mesh!,id,x,y):F2}    Polygon {id}"));
    }
    private bool VisibleAt(int i)
    {
        if(Selection!=null && !Selection.Contains(i)) return false;
        if(Isolate && region!=null && !region.Contains(i)) return false;
        if(Level is not float height) return true;
        var poly=mesh!.Polygons[i];
        bool below=false,above=false;
        foreach(int corner in poly.Corners)
        {
            float z=mesh.Vertices[corner].Z;
            below|=z<=height+Band; above|=z>=height-Band;
        }
        return below&&above;
    }
    // Polygon order matches the paint order for overlapping floors.
    private int Hit(float x,float y)
    {
        if(!ShowMesh) return -1;
        for(int k0=order.Length-1;k0>=0;k0--)
        {
            int i=order[k0];
            var s=shapes[i];
            bool inside=false;
            for(int j=0,k=s.Length-1;j<s.Length;k=j++)
            {
                var p=s[j]; var q=s[k];
                if((p.Y > -y)!=(q.Y > -y) && x<(q.X-p.X)*(-y-p.Y)/(q.Y-p.Y)+p.X) inside=!inside;
            }
            if(inside && VisibleAt(i) && (Level is not float z || Math.Abs(Elevation.At(mesh!,i,x,y)-z)<=Band)) return i;
        }
        return -1;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if(e.Button is MouseButtons.Right or MouseButtons.Middle)
        { rotating=ThreeD && e.Button==MouseButtons.Right; if(rotating) camera.BeginOrbit(); drag=e.Location; Capture=true; Cursor=Cursors.Hand; return; }
        if(mesh==null || e.Button!=MouseButtons.Left) return;
        float x=(e.X-ox)/scale,y=(oy-e.Y)/scale;
        if(background==null) Refresh();
        Vector3 pos=default;
        int id=ThreeD ? camera.Pick(e.X,e.Y,out pos) : Hit(x,y);
        if(id<0) { Message?.Invoke("Select a visible floor polygon."); return; }
        if(!ThreeD) pos=new Vector3(x,y,Elevation.At(mesh,id,x,y));
        if(start<0 || end>=0)
        {
            start=id; a=pos; end=-1; path.Clear();
            region=[id];
            var q=new Queue<int>(); q.Enqueue(id);
            while(q.TryDequeue(out int current))
                foreach(int n in mesh.Polygons[current].Links)
                    if(n>=0 && region.Add(n)) q.Enqueue(n);
            Message?.Invoke($"Region: {region.Count:N0} polygons. Click a destination.");
            Redraw();
        }
        else
        {
            end=id; b=pos;
            path=Routes.Find(mesh,start,end,a,b);
            float distance=0;
            for(int i=1;i<path.Count;i++) distance+=Vector3.Distance(path[i-1],path[i]);
            Message?.Invoke(path.Count==0 ? "Disconnected floors. No route." :
                $"A*   {path.Count-2:N0} crossings   /   ≈ {distance:F1} yalms");
            Invalidate();
        }
    }
    private PointF ScreenPoint(Vector3 v)
    {
        if(!ThreeD) return new(ox+scale*v.X,oy-scale*v.Y);
        var p=camera.Project(v);return new(p.X,p.Y);
    }
    private void DrawOrbit()
    {
        order=ShowMesh ? Enumerable.Range(0,shapes.Length).Where(VisibleAt).ToArray() : [];
        if(order.Length>0)
        {
            low=order.Min(i=>mesh!.Centers[i].Z);
            high=order.Max(i=>mesh!.Centers[i].Z);
        }
        camera.Relief=Blueprint;
        camera.Solid=Solid;
        int ColorAt(int i)
        {
            if(Blueprint)
            {
                float f=high-low<.01f?.5f:1-(mesh!.Centers[i].Z-low)/(high-low);
                bool active=region==null || region.Contains(i);
                return (active ? Color.FromArgb(12+(int)(20*f),65+(int)(54*f),99+(int)(65*f))
                    : Color.FromArgb(53,60,67)).ToArgb();
            }
            return Tint ? Shade(high-low<.01f?.25f:(mesh!.Centers[i].Z-low)/(high-low)).ToArgb()
            : Color.FromArgb(40,134,196).ToArgb();
        }
        camera.Render(mesh!,order,Width,Height,ColorAt,ShowEdges,(ShowSource || Solid) && drag==null ? source : null);
        var data=background!.LockBits(new Rectangle(0,0,Width,Height),
            System.Drawing.Imaging.ImageLockMode.WriteOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try { System.Runtime.InteropServices.Marshal.Copy(camera.Pixels,0,data.Scan0,camera.Pixels.Length); }
        finally { background.UnlockBits(data); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(mesh==null || Width<1 || Height<1) return;
        if(background==null)
        {
            background=new Bitmap(Width,Height);
            if(ThreeD) DrawOrbit();
            else { using var layer=Graphics.FromImage(background); DrawLayers(layer); }
        }
        var g=e.Graphics;
        g.DrawImageUnscaled(background,0,0);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if(Tint && !(ThreeD && Blueprint) && ShowMesh && order.Length>0)
        {
            g.FillRectangle(Brushes.Black,10,10,207,43);
            for(int i=0;i<192;i++)
            {
                using var pen=new Pen(Shade(i/191f));
                g.DrawLine(pen,17+i,17,17+i,24);
            }
            g.DrawString($"Z {low:F1}",Font,Brushes.White,15,28);
            string upper=$"{high:F1}";
            g.DrawString(upper,Font,Brushes.White,209-g.MeasureString(upper,Font).Width,28);
        }
        if(Level is float z && path.Any(v=>Math.Abs(v.Z-z)>Band))
            g.DrawString("Route extends outside slice",Font,Brushes.White,14,57);
        if(path.Count>1)
        {
            using var outline=new Pen(BackColor,5);
            using var route=new Pen(Color.FromArgb(93,255,177),2.8f);
            var pts=path.Select(ScreenPoint).ToArray();
            g.DrawLines(outline,pts); g.DrawLines(route,pts);
        }
        foreach(var point in Landmarks)
        {
            var v=ScreenPoint(point.Position);
            if(v.X<0 || v.X>Width || v.Y<0 || v.Y>Height) continue;
            if(point.Kind=="player") Pin(g,v,"Y",Color.Aquamarine);
            else if(point.Kind=="mark") Pin(g,v,"M",Color.Gold);
            else
            {
                g.FillRectangle(Brushes.DarkOrange,v.X-4,v.Y-4,8,8);
                g.DrawRectangle(Pens.Black,v.X-4,v.Y-4,8,8);
            }
            if(point==Selected)
            {
                var size=g.MeasureString(point.Name,Font);
                g.FillRectangle(Brushes.Black,v.X+10,v.Y-11,size.Width+8,size.Height+5);
                g.DrawString(point.Name,Font,Brushes.White,v.X+14,v.Y-9);
            }
        }
        if(start>=0) Pin(g,ScreenPoint(a),"A",Color.Aquamarine);
        if(end>=0) Pin(g,ScreenPoint(b),"B",Color.Gold);
        if(ThreeD)
        {
            g.DrawString("3D    Right-drag to orbit    Middle-drag to pan    Wheel to zoom",Font,Brushes.White,14,Height-30);
            return;
        }
        float units=MathF.Pow(10,MathF.Floor(MathF.Log10(100/scale)));
        if(units*scale<20) units*=5;
        else if(units*scale<50) units*=2;
        g.DrawLine(Pens.White,16,Height-16,16+units*scale,Height-16);
        g.DrawString($"{units:G3} yalms",Font,Brushes.White,14,Height-38);
    }
    private void Pin(Graphics g,PointF p,string label,Color color)
    {
        using var brush=new SolidBrush(color);
        g.FillEllipse(brush,p.X-10,p.Y-10,20,20);
        g.DrawEllipse(Pens.Black,p.X-10,p.Y-10,20,20);
        TextRenderer.DrawText(g,label,Font,new Rectangle((int)p.X-10,(int)p.Y-10,20,20),Color.Black,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    }
    private void DrawLayers(Graphics g)
    {
        g.Clear(BackColor);
        using var grid=new Pen(Color.FromArgb(27,41,58));
        float step=scale*MathF.Pow(10,MathF.Ceiling(MathF.Log10(32/scale)));
        for(float x=ox%step;x<Width;x+=step) g.DrawLine(grid,x,0,x,Height);
        for(float y=oy%step;y<Height;y+=step) g.DrawLine(grid,0,y,Width,y);
        using var transform=new Matrix(scale,0,0,scale,ox,oy);
        g.Transform=transform;
        if(ShowSource && source!=null)
        {
            using var pen=new Pen(Color.FromArgb(124,139,155),0);
            using var lines=new GraphicsPath();
            var v=source.Vertices; var f=source.Faces;
            for(int i=0;i<f.Length;i+=3)
            {
                int u=f[i]*3,w=f[i+1]*3,t=f[i+2]*3;
                if(Level is float h && (Math.Min(v[u+1],Math.Min(v[w+1],v[t+1]))>Band-h ||
                    Math.Max(v[u+1],Math.Max(v[w+1],v[t+1]))< -Band-h)) continue;
                lines.StartFigure();
                lines.AddLine(v[u],v[u+2],v[w],v[w+2]);
                lines.AddLine(v[w],v[w+2],v[t],v[t+2]);
                lines.CloseFigure();
                if(lines.PointCount>8192) { g.DrawPath(pen,lines); lines.Reset(); }
            }
            if(lines.PointCount>0) g.DrawPath(pen,lines);
        }
        if(!ShowMesh) return;
        var ids=Enumerable.Range(0,shapes.Length).Where(VisibleAt);
        order=(Level is float height ? ids.OrderByDescending(i=>Math.Abs(mesh!.Centers[i].Z-height)) :
            ids.OrderByDescending(i=>mesh!.Centers[i].Z)).ToArray();
        if(order.Length==0) return;
        low=order.Min(i=>mesh!.Centers[i].Z);
        high=order.Max(i=>mesh!.Centers[i].Z);
        using var fill=new SolidBrush(Color.FromArgb(ShowSource?158:235,40,134,196));
        using var border=new Pen(Color.FromArgb(130,211,250),0);
        using var edge=new Pen(Color.FromArgb(32,77,112),0);
        foreach(int i in order)
        {
            if(Tint) fill.Color=Color.FromArgb(ShowSource?158:245,
                Shade(high-low<.01f?.25f:(mesh!.Centers[i].Z-low)/(high-low)));
            var s=shapes[i];
            g.FillPolygon(fill,s);
            for(int j=0;j<s.Length;j++)
            {
                bool outer=mesh!.Polygons[i].Links[j]<0;
                if(outer||ShowEdges) g.DrawLine(outer?border:edge,s[j],s[(j+1)%s.Length]);
            }
        }
    }
}
