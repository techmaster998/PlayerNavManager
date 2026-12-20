using System.Numerics;
namespace PlayerNavManager.Navigation;

internal record Poly(int[] Corners,int[] Links);
internal sealed class Surface(Vector3[] vertices,Poly[] polygons)
{
    public SurfaceDetail[]? Detail { get; init; }
    public Source? Input { get; init; }
    public (float Cell, float Vertical)? BakeResolution { get; init; }
    public Vector3[] Vertices { get; } = vertices;
    public Poly[] Polygons { get; } = polygons;
    public Vector3[] Centers { get; } = polygons.Select(p => p.Corners.Aggregate(Vector3.Zero,
        (sum,id)=>sum+vertices[id])/p.Corners.Length).ToArray();
}

internal static class Routes
{
    // The shared edge midpoints keep the preview inside its convex corridor.
    public static List<Vector3> Find(Surface mesh, int start, int end, Vector3 a, Vector3 b)
    {
        var frontier=new PriorityQueue<int,float>();
        var cost=new Dictionary<int,float>{{start,0}};
        var parent=new Dictionary<int,(int From,Vector3 Portal)>();
        frontier.Enqueue(start,0);
        var closed=new HashSet<int>();
        while (frontier.TryDequeue(out int current,out _))
        {
            if (!closed.Add(current)) continue;
            if (current==end)
            {
                var path=new List<Vector3>{b};
                while (current!=start)
                {
                    var step=parent[current];
                    path.Add(step.Portal); current=step.From;
                }
                path.Add(a); path.Reverse(); return path;
            }
            var p=mesh.Polygons[current];
            for (int i=0;i<p.Links.Length;i++)
            {
                int next=p.Links[i];
                if(next<0 || closed.Contains(next)) continue;
                var portal=(mesh.Vertices[p.Corners[i]]+mesh.Vertices[p.Corners[(i+1)%p.Corners.Length]])*.5f;
                float g=cost[current]+Vector3.Distance(mesh.Centers[current],portal)+Vector3.Distance(portal,mesh.Centers[next]);
                if (cost.TryGetValue(next,out var previous) && g>=previous) continue;
                cost[next]=g;
                parent[next]=(current,portal);
                frontier.Enqueue(next,g+Vector3.Distance(mesh.Centers[next],mesh.Centers[end]));
            }
        }
        return [];
    }
}

internal static class Cache
{
    // PNAV v1: little endian. FFXI coordinates in yalms.
    // Single precision positions, 16-bit indices, FFFF = boundary.
    public static void Write(Stream stream,Surface m)
    {
        using var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true);
        w.Write("PNAV"u8); w.Write((ushort)(m.Detail==null?1:2));
        w.Write(checked((ushort)m.Vertices.Length)); w.Write(checked((ushort)m.Polygons.Length));
        foreach(var v in m.Vertices) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        foreach(var p in m.Polygons)
        {
            w.Write(checked((byte)p.Corners.Length));
            foreach(int c in p.Corners) w.Write(checked((ushort)c));
            foreach(int n in p.Links) w.Write(n<0 ? ushort.MaxValue : checked((ushort)n));
        }
        if(m.Detail!=null) SurfaceDetail.Write(w,m.Detail,m.Polygons.Length);
    }

    public static Surface Read(Stream stream)
    {
        using var r=new BinaryReader(stream,System.Text.Encoding.UTF8,true);
        var magic=r.ReadBytes(4);
        if(PNavCodec.IsEnvelope(magic))
        {
            stream.Position-=4;
            using var decoded=new MemoryStream(PNavCodec.Decode(stream),false);
            return Read(decoded);
        }
        if(!magic.AsSpan().SequenceEqual("PNAV"u8)) throw new InvalidDataException("Expected PNAV.");
        int version=r.ReadUInt16();
        if(version is not (1 or 2)) throw new InvalidDataException("Unsupported PNAV version.");
        var v=new Vector3[r.ReadUInt16()];
        var p=new Poly[r.ReadUInt16()];
        if(v.Length<3 || p.Length==0) throw new InvalidDataException("Empty mesh.");
        for(int i=0;i<v.Length;i++)
        {
            v[i]=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if(!float.IsFinite(v[i].LengthSquared()) || v[i].LengthSquared()>4e10f)
                throw new InvalidDataException("Invalid coordinate.");
        }
        for(int i=0;i<p.Length;i++)
        {
            int count=r.ReadByte();
            if(count is <3 or >6) throw new InvalidDataException("Invalid polygon.");
            var corners=new int[count]; var links=new int[count];
            for(int j=0;j<count;j++) corners[j]=r.ReadUInt16();
            for(int j=0;j<count;j++) { int n=r.ReadUInt16(); links[j]=n==65535 ? -1 : n; }
            if(corners.Any(c=>c>=v.Length)||links.Any(n=>n>=p.Length||n==i))
                throw new InvalidDataException("Invalid index.");
            p[i]=new(corners,links);
        }
        var detail=version==2 ? SurfaceDetail.Read(r,p.Length) : null;
        if(stream.Position!=stream.Length) throw new InvalidDataException("Unexpected PNAV data.");
        return new(v,p) { Detail=detail };
    }
}
