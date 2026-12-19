using System.Numerics;
namespace PlayerNavManager.Navigation;
internal static class GateResolver
{
    internal record Candidate(Vector3 Point,int Region,string Method);
    internal static Candidate? Suggest(Surface mesh,int[] regions,Vector3 point,List<WorldAudit.Hit> exact,bool entry)
    {
        // Never choose between distinct floors or regions automatically.
        if(exact.Count>0)
        {
            var near=exact.Where(h=>h.Delta<=3f).OrderBy(h=>h.Delta).ToArray();
            if(near.Length==0 || exact.Any(h=>h.Region!=near[0].Region || Math.Abs(h.Height-near[0].Height)>.1f))return null;
            return new(new(point.X,point.Y,near[0].Height),near[0].Region,"UNIQUE_FLOOR");
        }
        float radius=entry?.70f:.55f;
        var candidates=new List<(Vector3 Point,int Region,float Distance)>();
        for(int i=0;i<mesh.Polygons.Length;i++)
        {
            var poly=mesh.Polygons[i];
            for(int j=0;j<poly.Corners.Length;j++)
            {
                if(poly.Links[j]>=0)continue;
                var a=mesh.Vertices[poly.Corners[j]];var b=mesh.Vertices[poly.Corners[(j+1)%poly.Corners.Length]];
                var d=new Vector2(b.X-a.X,b.Y-a.Y);
                if(d.LengthSquared()<1e-8f)continue;
                float t=Math.Clamp(Vector2.Dot(new(point.X-a.X,point.Y-a.Y),d)/d.LengthSquared(),0,1);
                var p=Vector3.Lerp(a,b,t);
                float dist=Vector2.Distance(new(p.X,p.Y),new(point.X,point.Y));
                if(dist<=radius && Math.Abs(p.Z-point.Z)<=.45f)candidates.Add((p,regions[i],dist));
            }
        }
        if(candidates.Count==0)return null;
        var best=candidates.OrderBy(c=>c.Distance).First();
        if(candidates.Any(c=>c.Region!=best.Region || Math.Abs(c.Point.Z-best.Point.Z)>.1f))return null;
        return new(best.Point,best.Region,"UNIQUE_BOUNDARY");
    }
}
