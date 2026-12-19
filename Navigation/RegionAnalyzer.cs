using System.Numerics;
namespace PlayerNavManager.Navigation;
internal static class RegionAnalyzer
{
    internal static void Write(TextWriter writer,int zone,Surface mesh,int[] regions,
        List<(int Id,int[] Regions)> entries,List<(int Id,int[] Regions)> exits)
    {
        var groups=Enumerable.Range(0,regions.Length).GroupBy(i=>regions[i]);
        foreach(var group in groups)
        {
            var incoming=entries.Where(e=>e.Regions.Contains(group.Key)).Select(e=>e.Id).ToArray();
            var outgoing=exits.Where(e=>e.Regions.Contains(group.Key)).Select(e=>e.Id).ToArray();
            if(incoming.Length+outgoing.Length==0)continue;
            var min=new Vector3(float.PositiveInfinity);
            var max=new Vector3(float.NegativeInfinity);
            int count=0,boundaries=0;
            foreach(int i in group)
            {
                count++;
                var p=mesh.Polygons[i];
                boundaries+=p.Links.Count(n=>n<0);
                foreach(int c in p.Corners)
                {
                    min=Vector3.Min(min,mesh.Vertices[c]);
                    max=Vector3.Max(max,mesh.Vertices[c]);
                }
            }
            writer.WriteLine(FormattableString.Invariant($"{zone}\t{group.Key}\t{count}\t{boundaries}\t{min.X:R}\t{min.Y:R}\t{min.Z:R}\t{max.X:R}\t{max.Y:R}\t{max.Z:R}\t{string.Join(",",incoming)}\t{string.Join(",",outgoing)}"));
        }
    }
}
