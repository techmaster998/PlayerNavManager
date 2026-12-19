using System.Numerics;
namespace PlayerNavManager.Navigation;

// Orthographic camera in FFXI coordinates. Smaller world Z is higher.
internal sealed class Orbit
{
    internal float Yaw=.45f, Tilt=.62f, Scale=1;
    internal Vector2 Pan;
    private Vector3 center,right,up,near;
    private float fit=1;
    internal bool Relief, Solid;
    private void Basis()
    {
        right=new(MathF.Cos(Yaw),MathF.Sin(Yaw),0);
        var forward=new Vector3(-right.Y,right.X,0);
        up=forward*MathF.Sin(Tilt)-Vector3.UnitZ*MathF.Cos(Tilt);
        near=-forward*MathF.Cos(Tilt)-Vector3.UnitZ*MathF.Sin(Tilt);
    }
    private int width,height;
    private float[] depth=[];
    private int[] ids=[];
    internal int[] Pixels=[];
    internal void Fit(Surface mesh,IEnumerable<int> visible,int w=860,int h=680)
    {
        Basis();
        Vector3 min=new(float.MaxValue),max=new(float.MinValue);
        foreach(int i in visible)
            foreach(int j in mesh.Polygons[i].Corners)
            {
                var p=mesh.Vertices[j];
                Vector3 q=new(Vector3.Dot(p,right),Vector3.Dot(p,up),Vector3.Dot(p,near));
                min=Vector3.Min(min,q);
                max=Vector3.Max(max,q);
            }
        if(min.X>max.X) return;
        var c=(min+max)*.5f;
        center=right*c.X+up*c.Y+near*c.Z;
        fit=Math.Min(Math.Max(1,w-54)/Math.Max(.1f,max.X-min.X),Math.Max(1,h-64)/Math.Max(.1f,max.Y-min.Y));
        Pan=Vector2.Zero; Scale=1;
    }
    internal float PixelsPerUnit=>Scale*fit;
    internal void Focus(Vector3 p)
    {
        center=p;Pan=Vector2.Zero;
        Scale=Math.Clamp(Math.Min(width,height)/65f/fit,.1f,200);
    }
    internal void Zoom(Vector2 cursor,float steps)
    {
        float zoom=Math.Clamp(Scale*MathF.Pow(1.08f,steps),.1f,200);
        Pan=cursor-(cursor-Pan)*(zoom/Scale);
        Scale=zoom;
    }
    internal void BeginOrbit()
    {
        // Orbit the point under the viewport center, even after zoom and pan.
        var anchor=center+(-right*Pan.X+up*Pan.Y)/PixelsPerUnit;
        if(Pick(width/2,height/2,out var floor)>=0) anchor+=near*Vector3.Dot(floor-anchor,near);
        center=anchor;
        Pan=Vector2.Zero;
    }
    internal void Rotate(float dx,float dy)
    {
        Yaw+=dx*.005f;
        Tilt=Math.Clamp(Tilt+dy*.005f,-1.55f,1.55f);
        Basis();
    }
    internal Vector3 Project(Vector3 p)
    {
        var d=p-center;
        return new(width*.5f+Pan.X+Vector3.Dot(d,right)*PixelsPerUnit,
            height*.5f+Pan.Y-Vector3.Dot(d,up)*PixelsPerUnit,Vector3.Dot(d,near));
    }
    internal int Pick(int x,int y,out Vector3 world)
    {
        world=default;
        if(x<0||x>=width||y<0||y>=height) return -1;
        int i=y*width+x;
        if(ids[i]<0) return -1;
        world=center+near*depth[i]+(right*(x+.5f-width*.5f-Pan.X)-up*(y+.5f-height*.5f-Pan.Y))/PixelsPerUnit;
        return ids[i];
    }
    internal void Render(Surface mesh,int[] visible,int w,int h,Func<int,int> color,bool edges,Source? source)
    {
        width=w;height=h;
        if(Pixels.Length!=w*h) { Pixels=new int[w*h];ids=new int[w*h];depth=new float[w*h]; }
        Array.Fill(Pixels,unchecked((int)0xff080e16));
        Array.Fill(ids,-1);Array.Fill(depth,float.NegativeInfinity);
        Basis();
        if(source!=null)
        {
            var v=source.Vertices;var f=source.Faces;
            Vector3 Vertex(int i)=>new(v[i*3],-v[i*3+2],-v[i*3+1]);
            for(int j=0;j<f.Length;j+=3)
            {
                var a=Vertex(f[j]);var b=Vertex(f[j+1]);var c=Vertex(f[j+2]);
                int shade=74;
                if(Solid)
                {
                    var normal=Vector3.Cross(b-a,c-a);
                    float len=normal.Length();
                    if(len<.0001f) continue;
                    normal/=len;
                    shade=32+(int)(56*Math.Abs(Vector3.Dot(normal,new Vector3(.42f,-.48f,-.76f))));
                }
                Triangle(Project(a),Project(b),Project(c),-1,Rgb(shade-6,shade,shade+8),!Solid);
            }
        }
        var points=mesh.Vertices.Select(Project).ToArray();
        foreach(int id in visible)
        {
            var p=mesh.Polygons[id].Corners;
            if(Relief)
            {
                for(int k=0;k<p.Length;k++)
                {
                    if(mesh.Polygons[id].Links[k]>=0) continue;
                    int a=p[k],b=p[(k+1)%p.Length];
                    var baseA=Project(mesh.Vertices[a]+Vector3.UnitZ*1.4f);
                    var baseB=Project(mesh.Vertices[b]+Vector3.UnitZ*1.4f);
                    int wall=Rgb(12,44,65);
                    Triangle(points[a],points[b],baseB,-2,wall,false);
                    Triangle(points[a],baseB,baseA,-2,wall,false);
                }
            }
            int fill=color(id);
            for(int j=2;j<p.Length;j++)
                Triangle(points[p[0]],points[p[j-1]],points[p[j]],id,fill,edges);
        }
        if(Relief)
        {
            for(int y=1;y<height-1;y++)
            for(int x=1;x<width-1;x++)
            {
                int i=y*width+x;
                if(ids[i]<0) continue;
                if(ids[i-1]<0 || ids[i+1]<0 || ids[i-width]<0 || ids[i+width]<0)
                    Pixels[i]=Rgb(115,199,223);
                else if(Math.Abs(depth[i]-depth[i+1])>2.5f || Math.Abs(depth[i]-depth[i+width])>2.5f)
                    Pixels[i]=Rgb(74,142,163);
            }
        }
    }
    private static int Rgb(int r,int g,int b)=>unchecked((int)0xff000000)|(r<<16)|(g<<8)|b;
    private void Triangle(Vector3 a,Vector3 b,Vector3 c,int id,int fill,bool edges)
    {
        var min=Vector3.Min(a,Vector3.Min(b,c));
        var max=Vector3.Max(a,Vector3.Max(b,c));
        if(max.X<0||max.Y<0||min.X>=width||min.Y>=height) return;
        var u=b-a;var v=c-a;
        float det=u.X*v.Y-u.Y*v.X;
        if(Math.Abs(det)<.0001f) return;
        int left=Math.Max(0,(int)min.X),top=Math.Max(0,(int)min.Y);
        int end=Math.Min(width-1,(int)max.X),bottom=Math.Min(height-1,(int)max.Y);
        float unit=.68f/Math.Abs(det);
        float e1=unit*MathF.Sqrt(v.X*v.X+v.Y*v.Y),e2=unit*MathF.Sqrt(u.X*u.X+u.Y*u.Y);
        float e3=unit*MathF.Sqrt((v.X-u.X)*(v.X-u.X)+(v.Y-u.Y)*(v.Y-u.Y));
        for(int y=top;y<=bottom;y++)
        for(int x=left;x<=end;x++)
        {
            float dx=x+.5f-a.X,dy=y+.5f-a.Y;
            float s=(dx*v.Y-dy*v.X)/det,t=(u.X*dy-u.Y*dx)/det;
            if(s<0||t<0||s+t>1) continue;
            bool line=edges && (s<e1||t<e2||1-s-t<e3);
            if(id==-1 && !Solid && !line) continue;
            int i=y*width+x;
            float z=a.Z+s*u.Z+t*v.Z;
            // Lift coincident walkable floors above raster noise in OBJ view.
            if(z<depth[i] && !(id>=0 && ids[i]==-1 && depth[i]-z<.40f)) continue;
            depth[i]=z;ids[i]=id;
            Pixels[i]=line && id>=0 ? unchecked((int)0xff214963) : fill;
        }
    }
}
