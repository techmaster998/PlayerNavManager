using System.Numerics;
namespace PlayerNavManager.Navigation;

internal static class Diagnostics
{
    public static string Run(Source input)
    {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var mesh=Baker.Build(input,new());
        var elapsed=timer.ElapsedMilliseconds;
        using var stream=new MemoryStream();
        Cache.Write(stream,mesh);
        stream.Position=0;
        var copy=Cache.Read(stream);
        if(!copy.Vertices.SequenceEqual(mesh.Vertices)) throw new InvalidDataException("Round trip failed.");
        var components=new List<List<int>>();
        var seen=new HashSet<int>();
        for(int i=0;i<copy.Polygons.Length;i++)
        {
            if(!seen.Add(i)) continue;
            var group=new List<int>{i};
            components.Add(group);
            for(int k=0;k<group.Count;k++)
            {
                int id=group[k];
                var poly=copy.Polygons[id];
                for(int e=0;e<poly.Links.Length;e++)
                {
                    int n=poly.Links[e];
                    if(n<0) continue;
                    var other=copy.Polygons[n];
                    int j=Array.IndexOf(other.Links,id);
                    if(j<0 || other.Corners[j]!=poly.Corners[(e+1)%poly.Corners.Length] ||
                       other.Corners[(j+1)%other.Corners.Length]!=poly.Corners[e])
                        throw new InvalidDataException("Portal mismatch.");
                    if(seen.Add(n)) group.Add(n);
                }
            }
        }
        var largest=components.MaxBy(c=>c.Count)!;
        int start=largest[0], end=largest[^1];
        var route=Routes.Find(copy,start,end,copy.Centers[start],copy.Centers[end]);
        if(route.Count<2) throw new InvalidDataException("Connected route missing.");
        if(components.Count>1)
        {
            int island=components.First(c=>c!=largest)[0];
            if(Routes.Find(copy,start,island,copy.Centers[start],copy.Centers[island]).Count!=0)
                throw new InvalidDataException("Crossed disconnected regions.");
        }
        var heights=Elevation.Peaks(copy);
        return $"Z presets: {string.Join(", ",heights)}. {input.Name}: {input.Faces.Length/3:N0} triangles, {copy.Polygons.Length:N0} polygons, " +
            $"{components.Count:N0} regions, {largest.Count:N0} in largest, {route.Count-2} portals, {stream.Length:N0} bytes, {elapsed} ms bake.";
    }
}
