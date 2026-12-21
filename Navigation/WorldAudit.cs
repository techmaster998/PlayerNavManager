using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
namespace PlayerNavManager.Navigation;

internal static class WorldAudit
{
    internal record Gate(int Id,int From,int To,Vector3 Local,Vector2 Arrival,Vector2 Trigger);
    internal record Hit(int Region,float Height,float Delta,int Poly);
    internal static string Run(string addon,string folder,string report,IProgress<string> progress,bool buildRoutes=true,CancellationToken cancel=default)
    {
        var gates=new List<Gate>();
        var catalogPath=Path.Combine(addon,"modules","zone_lines.lua");
        var extendedPath=Path.Combine(addon,"modules","zone_lines_extended.lua");
        void ReadCatalog(string path)
        {
            foreach(var line in File.ReadLines(path))
            {
                var m=Regex.Match(line.Trim(),@"^\{([^{}]+)\},$");
                if(!m.Success) continue;
                var a=m.Groups[1].Value.Split(',').Select(x=>float.Parse(x,CultureInfo.InvariantCulture)).ToArray();
                if(a.Length!=9) throw new InvalidDataException("Unexpected catalog row.");
                gates.Add(new(gates.Count+1,(int)a[0],(int)a[1],new(a[2],a[3],a[4]),new(a[7],a[8]),new(a[5],a[6])));
            }
        }
        ReadCatalog(catalogPath);
        // Appending a separate supplemental catalog preserves existing cN
        // IDs and base fingerprints, so old indexes remain useful.
        bool hasExtended=File.Exists(extendedPath);
        if(hasExtended) ReadCatalog(extendedPath);
        if(gates.Count==0) throw new InvalidDataException("Empty gate catalog.");
        var files=new Dictionary<int,string>();
        foreach(var file in Directory.EnumerateFiles(folder,"*.pnav"))
        {
            var m=Regex.Match(Path.GetFileNameWithoutExtension(file),@"(?:^| - )(\d+)$");
            if(m.Success && int.TryParse(m.Groups[1].Value,out int z) &&
                (!files.ContainsKey(z)||Path.GetFileName(file).Contains(" - "))) files[z]=file;
        }
        if(files.Count==0) throw new InvalidDataException("No PNAV files found.");
        string target=Path.GetFullPath(Path.Combine(addon,"data","world-index.tsv"));
        if(new[]{report,report+".index.tsv",report+".candidates.tsv",report+".regions.tsv"}
            .Any(p=>string.Equals(Path.GetFullPath(p),target,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Choose a diagnostic report path separate from the active world index.");
        using var writer=new StreamWriter(report);
        writer.WriteLine("zone\tedge\tkind\tstatus\tx\ty\testimated_z\tmesh_z\tdelta\tregions");
        using var suggestions=new StreamWriter(report+".candidates.tsv");
        suggestions.WriteLine("zone\tedge\tkind\tmethod\tx\ty\tz\tregion");
        using var index=new StreamWriter(report+".index.tsv");
        index.WriteLine("PNWORLD2");
        long catalogHash=Fingerprint(catalogPath),extendedHash=hasExtended?Fingerprint(extendedPath):0;
        index.WriteLine($"catalog\t{catalogHash}");
        if(hasExtended) index.WriteLine($"extended\t{extendedHash}");
        string routeDir=Path.Combine(addon,"data","gate-routes");
        using var regionReport=new StreamWriter(report+".regions.tsv");
        regionReport.WriteLine("zone\tregion\tpolygons\tboundary_edges\tmin_x\tmin_y\tmin_z\tmax_x\tmax_y\tmax_z\tentries\texits");
        int count=0,passed=0,routes=0,endpointZones=0;
        foreach(int z in gates.SelectMany(g=>new[]{g.From,g.To}).Distinct().Order())
        {
            cancel.ThrowIfCancellationRequested();
            progress.Report($"Checking zone {z}... ({routes} routes calculated)");
            Surface? mesh=null;
            string missing="MISSING_MESH";long meshHash=0;
            if(files.TryGetValue(z,out var path))
            {
                try { using var stream=PNavCodec.OpenPayload(path); mesh=Cache.Read(stream); stream.Position=0; meshHash=Fingerprint(stream);index.WriteLine($"mesh\t{z}\t{meshHash}"); }
                catch(Exception) { missing="INVALID_MESH"; }
            }
            cancel.ThrowIfCancellationRequested();
            var regions=mesh==null?Array.Empty<int>():Regions(mesh);
            var probe=mesh==null?null:new GateProbe(mesh,regions,cancel);
            var entries=new List<(int Id,int[] Regions)>();
            var exits=new List<(int Id,int[] Regions)>();
            var entryPoints=new List<GateRouteBuilder.Endpoint>();
            var exitPoints=new List<GateRouteBuilder.Endpoint>();
            void Check(Gate g,bool entry,Vector3? point)
            {
                cancel.ThrowIfCancellationRequested();
                var hits=mesh!=null && point.HasValue?probe!.At(point.Value):new List<Hit>();
                var best=hits.OrderBy(h=>h.Delta).FirstOrDefault();
                var valid=best!=null && best.Delta<1.25f?hits.Where(h=>Math.Abs(h.Height-best.Height)<=.10001f && h.Delta<1.25f).Select(h=>h.Region).Distinct().Order().ToArray():Array.Empty<int>();
                string status=mesh==null?missing:point==null?"MISSING_LANDING":best==null?"NO_COVERAGE":valid.Length==0?"HEIGHT_MISMATCH":"OK";
                var correction=status=="HEIGHT_MISMATCH" && mesh!=null && point.HasValue
                    ?GateResolver.Suggest(mesh,regions,point.Value,hits,entry):null;
                if(correction?.Method=="UNIQUE_FLOOR")
                {
                    valid=new[]{correction.Region};
                    status="OK";
                }
                if(status=="OK" && !entry && mesh!=null && point.HasValue && best!=null)
                {
                    float h=correction?.Method=="UNIQUE_FLOOR"?correction.Point.Z:best.Height;
                    int steps=(int)Math.Ceiling(Vector2.Distance(new(point.Value.X,point.Value.Y),g.Trigger)/.6f);
                    for(int step=1;step<=steps;step++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        var xy=Vector2.Lerp(new(point.Value.X,point.Value.Y),g.Trigger,(float)step/steps);
                        var next=probe!.At(new(xy.X,xy.Y,h)).OrderBy(v=>v.Delta).FirstOrDefault();
                        if(next==null || next.Delta>.75f || !valid.Contains(next.Region))
                        { status="CROSSING_FAILED";valid=Array.Empty<int>();break; }
                        h=next.Height;
                    }
                }
                if(mesh!=null && point.HasValue && status is "HEIGHT_MISMATCH" or "NO_COVERAGE")
                {
                    var candidate=GateResolver.Suggest(mesh,regions,point.Value,hits,entry);
                    if(candidate!=null) suggestions.WriteLine(FormattableString.Invariant($"{z}\t{g.Id}\t{(entry?"entry":"exit")}\t{candidate.Method}\t{candidate.Point.X:R}\t{candidate.Point.Y:R}\t{candidate.Point.Z:R}\t{candidate.Region}"));
                }
                if(status=="OK" && correction?.Method=="UNIQUE_FLOOR")
                {
                    index.WriteLine(FormattableString.Invariant($"height\t{z}\tc{g.Id}\t{(entry?"entry":"exit")}\t{correction.Point.Z:R}"));
                    status="CORRECTED";
                }
                count++;if(status=="OK" || status=="CORRECTED")passed++;
                string F(float? n)=>n?.ToString("R",CultureInfo.InvariantCulture)??"";
                writer.WriteLine(string.Join("\t",z,g.Id,entry?"entry":"exit",status,F(point?.X),F(point?.Y),F(point?.Z),F(best?.Height),F(best?.Delta),string.Join(",",valid)));
                (entry?entries:exits).Add((g.Id,valid));
                if(buildRoutes&&mesh!=null&&point.HasValue&&best!=null&&valid.Length>0)
                {
                    float h=correction?.Method=="UNIQUE_FLOOR"?correction.Point.Z:best.Height;
                    var polygons=hits.Where(v=>valid.Contains(v.Region)&&Math.Abs(v.Height-h)<=.10001f).Select(v=>v.Poly).Distinct().Order().ToArray();
                    if(polygons.Length>0)(entry?entryPoints:exitPoints).Add(new(g.Id,new(point.Value.X,point.Value.Y,h),polygons));
                }
            }
            foreach(var g in gates.Where(g=>g.From==z)) Check(g,false,g.Local);
            foreach(var g in gates.Where(g=>g.To==z))
            {
                var reverse=gates.LastOrDefault(a=>a.From==z && a.To==g.From && a.Local.X==g.Arrival.X && a.Local.Y==g.Arrival.Y);
                Check(g,true,reverse?.Local);
            }
            if(mesh!=null) RegionAnalyzer.Write(regionReport,z,mesh,regions,entries,exits);
            foreach(var a in entries) foreach(var b in exits)
            {
                if(a.Regions.Intersect(b.Regions).Any()) index.WriteLine($"{z}\tc{a.Id}\tc{b.Id}");
                writer.WriteLine($"{z}\t{a.Id}>{b.Id}\tpair\t{(a.Regions.Intersect(b.Regions).Any()?"CONNECTED":"REJECTED")}\t\t\t\t\t\t");
            }
            if(buildRoutes&&mesh!=null&&entryPoints.Count>0)
            {
                progress.Report($"Calculating gate routes in zone {z}... ({routes} complete)");
                var builder=new GateRouteBuilder(mesh,cancel);
                string prefix=EndpointIndex.Base(Path.Combine(addon,"data","endpoint-routes"),z,meshHash,catalogHash,extendedHash);
                bool endpoint=files.TryGetValue(z,out var source)&&EndpointIndex.WriteLocator(prefix,mesh,source,meshHash,cancel);
                if(endpoint)endpointZones++;
                IEnumerable<GateRouteBuilder.PathResult> Generate()
                {
                    foreach(var entry in entryPoints)
                    {
                        var reachable=exitPoints.Where(e=>entries.First(a=>a.Id==entry.Id).Regions.Intersect(exits.First(b=>b.Id==e.Id).Regions).Any()).ToArray();
                        Action<int[],Vector3[],bool[]>? tree=endpoint?(parent,portals,closed)=>EndpointIndex.WriteTree(prefix,meshHash,entry,parent,portals,closed,cancel):null;
                        foreach(var route in builder.Build(entry,reachable,cancel,tree)){routes++;yield return route;}
                    }
                }
                GateRouteBuilder.WriteZone(routeDir,z,meshHash,catalogHash,extendedHash,Generate(),index,cancel);
            }
        }
        cancel.ThrowIfCancellationRequested();
        index.Dispose();
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.Copy(report+".index.tsv",temp);
            cancel.ThrowIfCancellationRequested();
            File.Move(temp,target,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        return $"{passed} / {count} catalog endpoints passed exact-floor checks. {routes} directional static routes generated; {endpointZones} fast endpoint indexes generated for compressed PNAV. Report: {report}";
    }
    internal static long Fingerprint(string path)
    {
        using var stream=File.OpenRead(path);
        return Fingerprint(stream);
    }
    internal static long Fingerprint(Stream stream)
    {
        long hash=0;
        var buffer=new byte[65536];
        int n;
        while((n=stream.Read(buffer,0,buffer.Length))>0)
            for(int i=0;i<n;i++)hash=(hash*31+buffer[i])%2147483647;
        return hash;
    }
    internal static int[] Regions(Surface mesh)
    {
        var ids=Enumerable.Repeat(-1,mesh.Polygons.Length).ToArray();
        for(int i=0;i<ids.Length;i++)
        {
            if(ids[i]>=0)continue;
            var q=new Queue<int>();q.Enqueue(i);ids[i]=i;
            while(q.TryDequeue(out int p))
                foreach(int n in mesh.Polygons[p].Links)
                    if(n>=0 && ids[n]<0){ids[n]=i;q.Enqueue(n);}
        }
        return ids;
    }
    // A conservative XY broad phase only: final triangle and height checks
    // are exactly the original probe, including ordering and overlapping floors.
    internal sealed class GateProbe
    {
        private readonly Surface mesh;
        private readonly int[] regions;
        private readonly Dictionary<(int,int),List<int>> grid=new();
        private readonly List<int> wide=new();
        private readonly bool fullScan;
        private static int Cell(float v)=>(int)Math.Floor(v/32);
        internal GateProbe(Surface mesh,int[] regions,CancellationToken cancel)
        {
            this.mesh=mesh;this.regions=regions;
            int references=0;
            for(int i=0;i<mesh.Polygons.Length;i++)
            {
                if((i&127)==0)cancel.ThrowIfCancellationRequested();
                var vertices=mesh.Detail!=null?mesh.Detail[i].Vertices:
                    mesh.Polygons[i].Corners.Select(k=>mesh.Vertices[k]).ToArray();
                float l=vertices.Min(v=>v.X),r=vertices.Max(v=>v.X);
                float b=vertices.Min(v=>v.Y),t=vertices.Max(v=>v.Y);
                // Include barycentric edge tolerance and float rounding.
                float pad=.05f+.001f*Math.Max(r-l,t-b);
                int x0=Cell(l-pad),x1=Cell(r+pad),y0=Cell(b-pad),y1=Cell(t+pad);
                long cells=(long)(x1-x0+1)*(y1-y0+1);
                if(cells>64){wide.Add(i);continue;}
                if(references+cells>500000){grid.Clear();wide.Clear();fullScan=true;return;}
                references+=(int)cells;
                for(int x=x0;x<=x1;x++)for(int y=y0;y<=y1;y++)
                {
                    if(!grid.TryGetValue((x,y),out var ids))grid[(x,y)]=ids=new();
                    ids.Add(i);
                }
            }
        }
        internal IEnumerable<int> Candidates(Vector3 p)
        {
            if(fullScan)return Enumerable.Range(0,mesh.Polygons.Length);
            if(!grid.TryGetValue((Cell(p.X),Cell(p.Y)),out var ids))return wide;
            return wide.Count==0?ids:ids.Concat(wide).Order();
        }
        internal List<Hit> At(Vector3 p)=>Probe(mesh,regions,p,Candidates(p));
    }
    internal static List<Hit> Probe(Surface mesh,int[] regions,Vector3 p,IEnumerable<int>? candidates=null)
    {
        var hits=new List<Hit>();
        foreach(int i in candidates??Enumerable.Range(0,mesh.Polygons.Length))
        {
            var corners=mesh.Polygons[i].Corners;
            float? h=null;
            if(mesh.Detail!=null) h=mesh.Detail[i].Sample(p.X,p.Y);
            else
            {
                var a=mesh.Vertices[corners[0]];
                for(int j=2;j<corners.Length;j++)
                {
                    var u=mesh.Vertices[corners[j-1]]-a;var v=mesh.Vertices[corners[j]]-a;
                    float d=u.X*v.Y-u.Y*v.X;if(Math.Abs(d)<1e-7f)continue;
                    float s=((p.X-a.X)*v.Y-(p.Y-a.Y)*v.X)/d,t=(u.X*(p.Y-a.Y)-u.Y*(p.X-a.X))/d;
                    if(s>=-.00001f && t>=-.00001f && s+t<=1.00001f){h=a.Z+s*u.Z+t*v.Z;break;}
                }
            }
            if(h.HasValue)hits.Add(new(regions[i],h.Value,Math.Abs(h.Value-p.Z),i));
        }
        return hits;
    }
}
