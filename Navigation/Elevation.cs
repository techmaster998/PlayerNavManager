using System.Numerics;
namespace PlayerNavManager.Navigation;

internal static class Elevation
{
    // Find common, nearly horizontal surfaces by projected area. Peaks are
    // suggested Z slices only, not game floor IDs or connectivity boundaries.
    public static float[] Peaks(Surface mesh)
    {
        var buckets=new Dictionary<int,double>();
        foreach(var p in mesh.Polygons)
        {
            var a=mesh.Vertices[p.Corners[0]];
            for(int j=2;j<p.Corners.Length;j++)
            {
                var b=mesh.Vertices[p.Corners[j-1]];
                var c=mesh.Vertices[p.Corners[j]];
                if(Math.Max(a.Z,Math.Max(b.Z,c.Z))-Math.Min(a.Z,Math.Min(b.Z,c.Z))>.4f) continue;
                int slot=(int)MathF.Round((a.Z+b.Z+c.Z)*2/3);
                var area=Math.Abs(Vector3.Cross(b-a,c-a).Z)*.5;
                buckets[slot]=buckets.GetValueOrDefault(slot)+area;
            }
        }
        var peaks=new List<float>();
        foreach(var pair in buckets.OrderByDescending(x=>x.Value))
        {
            float z=pair.Key*.5f;
            if(pair.Value>=2 && peaks.All(h=>Math.Abs(h-z)>=1.5f)) peaks.Add(z);
            if(peaks.Count==16) break;
        }
        return peaks.Order().ToArray();
    }

    public static float At(Surface mesh,int id,float x,float y)
        => Sample(mesh,id,x,y) ?? mesh.Centers[id].Z;

    private static float? Sample(Surface mesh,int id,float x,float y)
    {
        if(mesh.Detail!=null) return mesh.Detail[id].Sample(x,y);
        int[] corners=mesh.Polygons[id].Corners;
        var a=mesh.Vertices[corners[0]];
        for(int j=2;j<corners.Length;j++)
        {
            var u=mesh.Vertices[corners[j-1]]-a;
            var v=mesh.Vertices[corners[j]]-a;
            float det=u.X*v.Y-u.Y*v.X;
            if(Math.Abs(det)<1e-7f) continue;
            float s=((x-a.X)*v.Y-(y-a.Y)*v.X)/det;
            float t=(u.X*(y-a.Y)-u.Y*(x-a.X))/det;
            if(s>=-.00001f && t>=-.00001f && s+t<=1.00001f) return a.Z+s*u.Z+t*v.Z;
        }
        return null;
    }

    // Match the addon at the requested XYZ. No XY snapping or center fallback.
    public static (int Id,float Z) Locate(Surface mesh,Vector3 point)
    {
        var hit=Nearest(mesh,point);
        return Math.Abs(hit.Z-point.Z)<1.25f ? hit : (-1,float.NaN);
    }
    internal static (int Id,float Z) Nearest(Surface mesh,Vector3 point)
    {
        int id=-1;
        float best=float.PositiveInfinity, floor=float.NaN;
        for(int i=0;i<mesh.Polygons.Length;i++)
        {
            if(Sample(mesh,i,point.X,point.Y) is not float z) continue;
            float delta=Math.Abs(point.Z-z);
            if(delta<best) { best=delta; floor=z; id=i; }
        }
        return (id,floor);
    }
}
