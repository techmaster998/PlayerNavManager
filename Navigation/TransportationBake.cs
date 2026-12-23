using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
namespace PlayerNavManager.Navigation;

// Independent batch over existing PNAV meshes. No geometry rewrite.
// The graph only contains endpoints attached to a verified mesh floor.
// Candidate warp landings are not proof an NPC is there on retail.
internal static class TransportationBake
{
    internal sealed record Node(string Id,int Zone,string Kind,Vector3 Point);
    internal sealed record Edge(string From,string To,string Kind,double Cost);
    internal sealed record Graph(Dictionary<string,Node> Nodes,List<Edge> Edges,Dictionary<int,long> Meshes);
    private sealed record Gate(int Id,int From,int To,Vector3 Local,Vector2 Trigger,Vector2 Arrival);
    internal static string Build(string addon,string folder,string catalogFile,IProgress<string> progress,CancellationToken cancel)
    {
        string dir=Path.Combine(addon,"modules"),loc=catalogFile;
        if(!File.Exists(loc))throw new FileNotFoundException("Manager transportation catalog not found.",loc);
        var locations=TransportationCatalog.Read(loc);
        // Export the Manager-owned source catalog to PlayerNav atomically.
        string runtimeCatalog=Path.Combine(dir,"transport-locations.tsv");
        Directory.CreateDirectory(dir);
        string catalogTemp=runtimeCatalog+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.Copy(loc,catalogTemp,true); cancel.ThrowIfCancellationRequested(); File.Move(catalogTemp,runtimeCatalog,true); }
        finally { if(File.Exists(catalogTemp))File.Delete(catalogTemp); }
        var catalog=Path.Combine(dir,"zone_lines.lua");var extended=Path.Combine(dir,"zone_lines_extended.lua");
        var gates=new List<Gate>();
        void ReadGates(string file)
        {
            foreach(string line in File.ReadLines(file))
            {
                var m=Regex.Match(line.Trim(),@"^\{([^{}]+)\},$");
                if(!m.Success)continue;
                var a=m.Groups[1].Value.Split(',').Select(x=>float.Parse(x,CultureInfo.InvariantCulture)).ToArray();
                if(a.Length!=9 || a.Any(n=>!float.IsFinite(n)))throw new InvalidDataException("Invalid gate catalog.");
                gates.Add(new(gates.Count+1,(int)a[0],(int)a[1],new(a[2],a[3],a[4]),new(a[5],a[6]),new(a[7],a[8])));
            }
        }
        ReadGates(catalog);if(File.Exists(extended))ReadGates(extended);
        if(gates.Count==0)throw new InvalidDataException("No walking gates.");
        var files=new Dictionary<int,string>();
        foreach(string file in Directory.EnumerateFiles(folder,"*.pnav").Order())
        {
            var m=Regex.Match(Path.GetFileNameWithoutExtension(file),@"(?:^| - )(\d+)$");
            if(m.Success&&int.TryParse(m.Groups[1].Value,out int z)&&(!files.ContainsKey(z)||Path.GetFileName(file).Contains(" - ")))files[z]=file;
        }
        if(files.Count==0)throw new InvalidDataException("No PNAV meshes found.");
        var graph=new Graph(new(),new(),new());
        var checks=new List<string>();
        string data=Path.Combine(addon,"data");
        string output=Path.Combine(data,"transport-network.tsv");
        string header=FormattableString.Invariant($"PNTRANS2\t{WorldAudit.Fingerprint(loc)}\t{WorldAudit.Fingerprint(catalog)}\t{(File.Exists(extended)?WorldAudit.Fingerprint(extended):0)}");
        Graph? previous=null;
        if(File.Exists(output))
        {
            try
            {
                using var r=File.OpenText(output);
                if(r.ReadLine()==header)previous=ReadGraph(output);
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or FormatException or OverflowException)
            { previous=null; }
        }
        int reused=0;
        foreach(int z in gates.SelectMany(g=>new[]{g.From,g.To}).Concat(locations.Select(p=>p.Zone)).Distinct().Order())
        {
            cancel.ThrowIfCancellationRequested();
            progress.Report($"Transportation: zone {z} ({graph.Nodes.Count} endpoints; {graph.Edges.Count} walking paths)");
            if(!files.TryGetValue(z,out var file)){checks.Add($"{z}\tmissing mesh");continue;}
            Surface mesh;
            long hash;
            try
            {
                using var payload=PNavCodec.OpenPayload(file);
                hash=WorldAudit.Fingerprint(payload);
                if(previous!=null&&previous.Meshes.TryGetValue(z,out long old)&&old==hash)
                {
                    graph.Meshes[z]=hash;
                    foreach(var n in previous.Nodes.Values.Where(n=>n.Zone==z))graph.Nodes.Add(n.Id,n);
                    foreach(var e in previous.Edges.Where(e=>e.Kind=="walk"&&previous.Nodes[e.From].Zone==z))graph.Edges.Add(e);
                    reused++;continue;
                }
                payload.Position=0;mesh=Cache.Read(payload);
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or OverflowException){checks.Add($"{z}\tinvalid mesh");continue;}
            graph.Meshes[z]=hash;
            var regions=WorldAudit.Regions(mesh);var probe=new WorldAudit.GateProbe(mesh,regions,cancel);
            var nodes=new List<(Node Node,GateRouteBuilder.Endpoint Endpoint,bool Source,bool Target)>();
            void Attach(string id,string kind,Vector3 point,bool source,bool target,Vector2? trigger=null,bool serverCandidate=false)
            {
                cancel.ThrowIfCancellationRequested();
                var hits=probe.At(point).OrderBy(h=>h.Delta).ToArray();
                // Older server tables sometimes inverted the vertical sign.
                // Accept a mirror only if there is exactly one nearby floor
                // component at this XY and the mirror is an exact match.
                if(serverCandidate && hits.Length>0 && hits[0].Delta>1.25f &&
                    hits.All(h=>Math.Abs(h.Height-hits[0].Height)<=.1f&&h.Region==hits[0].Region) &&
                    Math.Abs(hits[0].Height+point.Z)<=1.25f)
                {
                    point.Z=-point.Z;hits=probe.At(point).OrderBy(h=>h.Delta).ToArray();
                    checks.Add($"{z}\t{id}\tvertical sign corrected; candidate only");
                }
                if(hits.Length==0 || hits[0].Delta>1.25f){checks.Add($"{z}\t{id}\tno exact floor");return;}
                var best=hits[0];
                // Coincident floors/components must not bridge disconnected regions.
                var valid=hits.Where(h=>h.Delta<=1.25f&&Math.Abs(h.Height-best.Height)<=.1f).ToArray();
                if(valid.Select(h=>h.Region).Distinct().Count()!=1){checks.Add($"{z}\t{id}\tambiguous floor");return;}
                if(trigger is Vector2 end)
                {
                    float height=best.Height;var start=new Vector2(point.X,point.Y);int steps=(int)Math.Ceiling(Vector2.Distance(start,end)/.6f);
                    for(int i=1;i<=steps;i++)
                    {
                        var xy=Vector2.Lerp(start,end,(float)i/steps);
                        var next=probe.At(new(xy.X,xy.Y,height)).OrderBy(h=>h.Delta).FirstOrDefault();
                        if(next==null||next.Delta>.75f||next.Region!=best.Region){checks.Add($"{z}\t{id}\tunsafe crossing");return;}
                        height=next.Height;
                    }
                }
                var node=new Node(id,z,kind,new(point.X,point.Y,best.Height));
                graph.Nodes.Add(id,node);
                nodes.Add((node,new(nodes.Count+1,node.Point,valid.Select(h=>h.Poly).Distinct().ToArray()),source,target));
            }
            foreach(var g in gates.Where(g=>g.From==z))Attach($"g{g.Id}e","exit",g.Local,false,true,g.Trigger);
            foreach(var g in gates.Where(g=>g.To==z))
            {
                var reverse=gates.LastOrDefault(a=>a.From==z&&a.To==g.From&&a.Local.X==g.Arrival.X&&a.Local.Y==g.Arrival.Y);
                if(reverse!=null)Attach($"g{g.Id}a","entry",reverse.Local,true,false);
            }
            foreach(var p in locations.Where(p=>p.Zone==z))Attach(p.Id,p.Kind,p.Candidate,true,true,serverCandidate:p.Source!="superwarp");
            if(nodes.Count==0)continue;
            var builder=new GateRouteBuilder(mesh,cancel);
            var targets=nodes.Where(n=>n.Target).Select(n=>n.Endpoint).ToArray();
            foreach(var n in nodes.Where(n=>n.Source))
            {
                foreach(var route in builder.Build(n.Endpoint,targets,cancel))
                {
                    if(route.Entry==route.Exit)continue;
                    graph.Edges.Add(new(n.Node.Id,nodes[route.Exit-1].Node.Id,"walk",route.Distance));
                }
            }
        }
        foreach(var g in gates)
        {
            string from=$"g{g.Id}e",to=$"g{g.Id}a";
            if(graph.Nodes.ContainsKey(from)&&graph.Nodes.ContainsKey(to)) graph.Edges.Add(new(from,to,"cross",12));
        }
        cancel.ThrowIfCancellationRequested();
        Directory.CreateDirectory(data);
        string temp=output+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var w=new StreamWriter(temp))
            {
                w.WriteLine(header);
                foreach(var (z,h) in graph.Meshes.OrderBy(p=>p.Key))w.WriteLine($"mesh\t{z}\t{h}");
                foreach(var n in graph.Nodes.Values.OrderBy(n=>n.Id,StringComparer.Ordinal))
                    w.WriteLine(FormattableString.Invariant($"node\t{n.Id}\t{n.Zone}\t{n.Kind}\t{n.Point.X:R}\t{n.Point.Y:R}\t{n.Point.Z:R}"));
                foreach(var e in graph.Edges)w.WriteLine(FormattableString.Invariant($"edge\t{e.From}\t{e.To}\t{e.Kind}\t{e.Cost:R}"));
            }
            cancel.ThrowIfCancellationRequested();File.Move(temp,output,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
        var diagnostics=Path.Combine(addon,"diagnostics");Directory.CreateDirectory(diagnostics);
        File.WriteAllLines(Path.Combine(diagnostics,"transport-audit.tsv"),checks.Prepend($"Reused {reused} unchanged zones; rejected rows below refer to rebuilt zones."));
        int attached=locations.Count(p=>graph.Nodes.ContainsKey(p.Id));
        return $"Transportation graph: {attached}/{locations.Length} locations attached, {graph.Edges.Count} links, {graph.Meshes.Count} meshes ({reused} unchanged reused). Rejected endpoints: {checks.Count}.";
    }
    internal static Graph ReadGraph(string path)
    {
        using var r=File.OpenText(path);if(r.BaseStream.Length>32*1024*1024||r.ReadLine() is not string header||!(header.StartsWith("PNTRANS1\t")||header.StartsWith("PNTRANS2\t")))throw new InvalidDataException("Invalid transportation graph.");
        var g=new Graph(new(),new(),new());
        while(r.ReadLine() is string line)
        {
            var p=line.Split('\t');if(p.Length==3&&p[0]=="mesh")g.Meshes.Add(int.Parse(p[1]),long.Parse(p[2]));
            else if(p.Length==7&&p[0]=="node")
            {
                float F(int i)=>float.Parse(p[i],CultureInfo.InvariantCulture);
                var n=new Node(p[1],int.Parse(p[2]),p[3],new(F(4),F(5),F(6)));if(!TransportationCatalog.Finite(n.Point))throw new InvalidDataException("Invalid graph point.");g.Nodes.Add(n.Id,n);
            }
            else if(p.Length==5&&p[0]=="edge")
            {
                var cost=double.Parse(p[4],CultureInfo.InvariantCulture);
                if(!double.IsFinite(cost)||cost<0||!g.Nodes.ContainsKey(p[1])||!g.Nodes.ContainsKey(p[2])||p[3] is not ("walk" or "cross"))throw new InvalidDataException("Invalid graph edge.");
                g.Edges.Add(new(p[1],p[2],p[3],cost));
            }
            else throw new InvalidDataException("Invalid graph record.");
        }
        return g;
    }
}
