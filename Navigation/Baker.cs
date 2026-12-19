using System.Globalization;
using System.Numerics;
using DotRecast.Recast;
using DotRecast.Recast.Geom;

namespace PlayerNavManager.Navigation;

internal sealed record Source(string Name, float[] Vertices, int[] Faces)
{
    public static Source Load(string path) => ObjParser.Load(path);

    public static Source Demo()
    {
        var v = new List<float>();
        var f = new List<int>();
        void Floor(float left, float top, float right, float bottom)
        {
            int n = v.Count / 3;
            v.AddRange([left,0,top, left,0,bottom, right,0,bottom, right,0,top]);
            f.AddRange([n,n+1,n+2,n,n+2,n+3]);
        }
        Floor(-24,-14,-8,14); Floor(8,-14,24,14);
        Floor(-8,-12,8,-6); Floor(-8,6,8,12);
        Floor(-4,-2,4,2); // intentionally disconnected island
        return new("Practice rooms", v.ToArray(), f.ToArray());
    }
}

internal record Settings(float Cell=.3f, float Radius=.6f, float Height=1.8f, float Climb=.5f,
    float Slope=45, bool Reverse=false, bool FilterLayers=true, bool Detail=false);

internal static class Baker
{
    // Only referenced vertices contribute to the bake bounds. Keep the original
    // OBJ for the wireframe and for subsequent bakes at different resolutions.
    internal static (float Cell, float Vertical) Resolution(float width,float depth,float height,float requested)
    {
        float cell=requested;
        while (Math.Ceiling(width/cell)*Math.Ceiling(depth/cell)>9_000_000 ||
               Math.Ceiling(Math.Max(width,depth)/cell)>16_000)
        {
            cell=MathF.Round(cell+.01f,2);
            if(cell>2) throw new InvalidDataException(
                $"OBJ spans {width:F1} × {depth:F1} yalms. Even 2.00 cells exceed the grid budget. Check for distant faces.");
        }
        float vertical=Math.Max(.1f, MathF.Ceiling(height/40f)/100f);
        if(vertical>.25f) throw new InvalidDataException(
            $"OBJ elevation spans {height:F1} yalms. Check for distant faces or crop vertically. Horizontal cell size cannot fix this.");
        return (cell,vertical);
    }

    public static Surface Build(Source source, Settings s, BakeProbe? probe=null, bool legacyProvider=false)
    {
        try { return BuildCore(source,s,probe,legacyProvider); }
        catch(InvalidDataException ex) when(ex.Message.StartsWith("OBJ elevation spans",StringComparison.Ordinal))
        {
            var filtered=s.FilterLayers?CollisionLayers.ForBake(source):source;
            var parts=BakeRecovery.Split(filtered,Math.Max(10,s.Height+s.Climb));
            if(parts.Length<2) throw;
            probe?.Mark("RECOVERY_ELEVATION",$"parts={parts.Length}");
            var meshes=parts.Select(part=>BuildCore(part,s with { FilterLayers=false },probe,legacyProvider)).ToArray();
            return BakeRecovery.Combine(filtered,meshes);
        }
    }

    private static Surface BuildCore(Source source, Settings s, BakeProbe? probe, bool legacyProvider)
    {
        if(s.FilterLayers) source=CollisionLayers.ForBake(source);
        probe?.Mark("FILTER",$"triangles={source.Faces.Length/3}; vertices={source.Vertices.Length/3}");
        var faces = (int[])source.Faces.Clone();
        if (s.Reverse)
            for (int i=0;i<faces.Length;i+=3) (faces[i],faces[i+2])=(faces[i+2],faces[i]);
        var used=new int[source.Vertices.Length/3];
        foreach(int id in faces) used[id]=1;
        var compact=new float[used.Sum()*3];
        for(int i=0,k=0;i<used.Length;i++)
        {
            if(used[i]==0) continue;
            Array.Copy(source.Vertices,3*i,compact,3*k,3);
            used[i]=k++;
        }
        for(int i=0;i<faces.Length;i++) faces[i]=used[faces[i]];
        probe?.Mark("COMPACT_GEOMETRY",$"vertices={compact.Length/3}; triangles={faces.Length/3}");
        var input = legacyProvider ? new RcSampleInputGeomProvider(compact,faces) : null;
        var (lo,hi)=input==null ? DirectRecast.Bounds(compact) : (input.GetMeshBoundsMin(),input.GetMeshBoundsMax());
        probe?.Mark("INPUT_PROVIDER",FormattableString.Invariant($"width={hi.X-lo.X}; depth={hi.Z-lo.Z}; height={hi.Y-lo.Y}; compact_vertices={compact.Length/3}; provider={(legacyProvider?"legacy":"direct")}"));
        float cell,vertical;
        RcBuilderResult result;
        try
        {
            (cell,vertical)=Resolution(hi.X-lo.X,hi.Z-lo.Z,hi.Y-lo.Y,s.Cell);
            
            result = BakeRecovery.Contours((partition,error,attemptCell)=>{
                cell=attemptCell;
                probe?.Mark("CONFIG",FormattableString.Invariant($"cell={cell}; vertical={vertical}; grid_x={Math.Ceiling((hi.X-lo.X)/cell)}; grid_y={Math.Ceiling((hi.Z-lo.Z)/cell)}; detail={s.Detail}; partition={partition}; error={error}"));
                var cfg = new RcConfig(partition,cell,vertical,s.Slope,s.Height,s.Radius,s.Climb,
                    4,12,12,error,6,6,1,true,true,true,new RcAreaModification(1),s.Detail);
                var builderConfig=new RcBuilderConfig(cfg,lo,hi);
                var attempt=input==null ? DirectRecast.Build(compact,faces,builderConfig) : new RcBuilder().Build(input,builderConfig,false);
                if(attempt.Mesh.npolys>=32768 || attempt.Mesh.nverts>=65535)
                    throw new InvalidDataException($"Too many polygons or vertices: {attempt.Mesh.npolys} polygons; {attempt.Mesh.nverts} vertices.");
                if(attempt.Mesh.npolys==0) throw new InvalidDataException("No walkable areas. Check face winding and clearance.");
                return attempt;
            },cell,probe);
        }
        catch(Exception ex) when(probe!=null && (ex is InvalidDataException ||
            BakeRecovery.ContourFailure(ex) || BakeRecovery.ComplexityFailure(ex)))
        {
            probe.Mark("GEOMETRY_FAILURE",ex.Message);
            try { GeometryProfile.Report(compact,faces,probe.Mark); }
            catch(Exception diagnostic) { probe.Mark("GEOMETRY_DIAGNOSTIC_ERROR",diagnostic.Message); }
            throw;
        }
        probe?.Mark("RECAST_BUILD");
        if(probe!=null)
            foreach(var tick in result.Context.ToList().OrderBy(t=>t.Key,StringComparer.Ordinal))
                probe.Telemetry(tick.Key,tick.Ticks/(double)TimeSpan.TicksPerMillisecond);
        var m = result.Mesh;
        if (m.npolys == 0) throw new InvalidDataException("No walkable areas. Check face winding and clearance.");
        if (m.npolys >= 32768 || m.nverts >= 65535) throw new InvalidDataException("Too many polygons or vertices. Increase cell size.");
        var vertices = new Vector3[m.nverts];
        for (int i=0; i<m.nverts; i++)
            vertices[i] = new(m.bmin.X+m.verts[3*i]*m.cs,-(m.bmin.Z+m.verts[3*i+2]*m.cs),
                -(m.bmin.Y+m.verts[3*i+1]*m.ch));
        var polygons = new Poly[m.npolys];
        for (int i=0;i<polygons.Length;i++)
        {
            int offset=i*2*m.nvp;
            var ids=new List<int>();
            var neighbors=new List<int>();
            for (int j=0;j<m.nvp && m.polys[offset+j]!=65535;j++)
            {
                ids.Add(m.polys[offset+j]);
                int adj=m.polys[offset+m.nvp+j];
                neighbors.Add(adj>=0 && adj<m.npolys ? adj : -1);
            }
            polygons[i]=new(ids.ToArray(),neighbors.ToArray());
        }
        probe?.Mark("POLYGON_CONVERT",$"polygons={polygons.Length}; vertices={vertices.Length}");
        var detail=s.Detail ? SurfaceDetail.FromRecast(result.MeshDetail,polygons.Length) : null;
        probe?.Mark("DETAIL_CONVERT");
        return new(vertices,polygons) { Input=source, BakeResolution=(cell,vertical), Detail=detail };
    }
}
