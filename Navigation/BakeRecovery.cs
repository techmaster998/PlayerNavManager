using System.Numerics;
using DotRecast.Recast;

namespace PlayerNavManager.Navigation;

internal static class BakeRecovery
{
    internal static bool ContourFailure(Exception ex) =>
        ex.Message.Contains("Bad outline",StringComparison.OrdinalIgnoreCase);

    internal static RcBuilderResult Contours(Func<RcPartition,float,RcBuilderResult> build,BakeProbe? probe)
    {
        try { return build(RcPartition.WATERSHED,1.1f); }
        catch(Exception ex) when(ContourFailure(ex))
        {
            probe?.Mark("RECOVERY_CONTOUR",ex.Message+"; partition=MONOTONE; error=0.5");
            return build(RcPartition.MONOTONE,.5f);
        }
    }

    // Split only across empty vertical space; never cut a triangle or discard a layer.
    internal static Source[] Split(Source source,float gap)
    {
        var v=source.Vertices; var f=source.Faces;
        var ranges=new (int Face,float Low,float High)[f.Length/3];
        for(int i=0;i<ranges.Length;i++)
        {
            float a=v[3*f[3*i]+1],b=v[3*f[3*i+1]+1],c=v[3*f[3*i+2]+1];
            ranges[i]=(i,Math.Min(a,Math.Min(b,c)),Math.Max(a,Math.Max(b,c)));
        }
        Array.Sort(ranges,(a,b)=>a.Low.CompareTo(b.Low));
        var parts=new List<Source>(); var ids=new List<int>();
        float high=float.NegativeInfinity;
        void Flush()
        {
            if(ids.Count==0) return;
            parts.Add(source with { Faces=ids.ToArray() }); ids.Clear();
        }
        foreach(var range in ranges)
        {
            if(range.Low-high>gap) Flush();
            high=Math.Max(high,range.High);
            int i=range.Face*3;
            ids.Add(f[i]); ids.Add(f[i+1]); ids.Add(f[i+2]);
        }
        Flush();
        return parts.ToArray();
    }

    internal static Surface Combine(Source source,IReadOnlyList<Surface> parts)
    {
        var vertices=new List<Vector3>(); var polygons=new List<Poly>();
        var details=new List<SurfaceDetail>();
        bool detail=parts[0].Detail!=null;
        foreach(var part in parts)
        {
            if((part.Detail!=null)!=detail) throw new InvalidDataException("Mixed detail modes.");
            int v=vertices.Count,p=polygons.Count;
            vertices.AddRange(part.Vertices);
            foreach(var poly in part.Polygons)
                polygons.Add(new(poly.Corners.Select(i=>i+v).ToArray(),
                    poly.Links.Select(i=>i<0?-1:i+p).ToArray()));
            if(detail) details.AddRange(part.Detail!);
        }
        if(vertices.Count>=65535 || polygons.Count>=32768)
            throw new InvalidDataException("Combined mesh exceeds PNAV limits.");
        return new(vertices.ToArray(),polygons.ToArray()) { Input=source,
            Detail=detail?details.ToArray():null,
            BakeResolution=(parts.Max(p=>p.BakeResolution!.Value.Cell),parts.Max(p=>p.BakeResolution!.Value.Vertical)) };
    }
}
