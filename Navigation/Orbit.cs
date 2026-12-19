using System.Numerics;
namespace PlayerNavManager.Navigation;

// Orthographic camera in FFXI coordinates. Smaller world Z is higher.
internal sealed class Orbit
{
    internal float Yaw=.45f, Tilt=.82f, Scale=1;
    internal Vector2 Pan;
    private Vector3 center,right,up,near;
    private float fit;
    private int width,height;
    private float[] depth=[];
    private int[] ids=[];
    internal int[] Pixels=[];
    internal void Fit(Surface mesh,IEnumerable<int> visible)
    {
        Vector3 min=new(float.MaxValue),max=new(float.MinValue);
        foreach(int i in visible)
            foreach(int j in mesh.Polygons[i].Corners)
            {
                min=Vector3.Min(min,mesh.Vertices[j]);
                max=Vector3.Max(max,mesh.Vertices[j]);
            }
        if(min.X>max.X) return;
        center=(min+max)*.5f;
        fit=Math.Max(1,Vector3.Distance(max,min));
        Pan=Vector2.Zero; Scale=1;
    }
    private float PixelsPerUnit=>Math.Max(1,Math.Min(width,height)-40)*Scale/Math.Max(1,fit);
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
        Array.Fill(Pixels,unchecked((int)0xff0f1825));
        Array.Fill(ids,-1);Array.Fill(depth,float.NegativeInfinity);
        right=new(MathF.Cos(Yaw),MathF.Sin(Yaw),0);
        var forward=new Vector3(-right.Y,right.X,0);
        up=forward*MathF.Sin(Tilt)-Vector3.UnitZ*MathF.Cos(Tilt);
        near=-forward*MathF.Cos(Tilt)-Vector3.UnitZ*MathF.Sin(Tilt);
        if(source!=null)
        {
            var v=source.Vertices;var f=source.Faces;
            Vector3 Vertex(int i)=>Project(new(v[i*3],-v[i*3+2],-v[i*3+1]));
            for(int j=0;j<f.Length;j+=3)
                Triangle(Vertex(f[j]),Vertex(f[j+1]),Vertex(f[j+2]),-1,unchecked((int)0xff53677e),true);
        }
        var points=mesh.Vertices.Select(Project).ToArray();
        foreach(int id in visible)
        {
            var p=mesh.Polygons[id].Corners;
            int fill=color(id);
            for(int j=2;j<p.Length;j++)
                Triangle(points[p[0]],points[p[j-1]],points[p[j]],id,fill,edges);
        }
    }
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
            if(id<0 && !line) continue;
            int i=y*width+x;
            float z=a.Z+s*u.Z+t*v.Z;
            if(z<depth[i]) continue;
            depth[i]=z;ids[i]=id;
            Pixels[i]=line && id>=0 ? unchecked((int)0xff214963) : fill;
        }
    }
}
