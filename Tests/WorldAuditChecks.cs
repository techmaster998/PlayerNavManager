using PlayerNavManager.Navigation;
using System.Numerics;

internal static class WorldAuditChecks
{
    internal static void Run()
    {
        string root=Path.Combine(Path.GetTempPath(),"PNAV-audit-"+Guid.NewGuid().ToString("N"));
        try
        {
            string modules=Path.Combine(root,"modules");
            string data=Path.Combine(root,"data");
            Directory.CreateDirectory(modules);
            Directory.CreateDirectory(data);
            string baseFile=Path.Combine(modules,"zone_lines.lua");
            File.WriteAllText(baseFile,"return {\n{1,2,1,1,0,3,1,1,1},\n{2,1,1,1,0,3,1,1,1},\n}\n");
            var mesh=new Surface([new(0,0,0),new(40,0,0),new(0,40,0),..Enumerable.Repeat(new Vector3(0,0,0),128)],
                [new([0,1,2],[-1,-1,-1])]);
            for(int z=1;z<=3;z++)
            {
                using var stream=File.Create(Path.Combine(data,z+".pnav"));
                Cache.Write(stream,mesh);
            }
            string report=Path.Combine(root,"audit.tsv");
            var progress=new Progress<string>(_=>{});
            string index=Path.Combine(data,"world-index.tsv");
            WorldAudit.Run(root,data,report,progress);
            var original=File.ReadAllLines(index);
            string baseHash=original.Single(s=>s.StartsWith("catalog\t"));
            if(original.Any(s=>s.StartsWith("extended\t")) || !original.Contains("2\tc1\tc2"))
                throw new Exception("Base world index not preserved.");

            if(!original.Any(s=>s.StartsWith("route\t2\tc1\tc2\t"))||
               !Directory.EnumerateFiles(Path.Combine(data,"gate-routes"),"*.tsv").Any())
                throw new Exception("Static route database was not written.");
            // Gate cache respects reciprocal links and disconnected floors.
            var linked=new Surface([new(0,0,0),new(8,0,0),new(0,8,0),new(8,8,0),
                new(0,0,6),new(8,0,6),new(0,8,6)],
                [new([0,1,2],[-1,1,-1]),new([2,1,3],[0,-1,-1]),new([4,5,6],[-1,-1,-1])]);
            var builder=new GateRouteBuilder(linked,default);
            var paths=builder.Build(new(1,new(1,1,0),[0]),
                [new(2,new(7,7,0),[1]),new(3,new(1,1,6),[2])],default).ToArray();
            if(paths.Length!=1||paths[0].Route.Length!=2||paths[0].Route[1].Point!=new Vector3(4,4,0)||
                Math.Abs(paths[0].Distance-Math.Sqrt(72))>.001)
                throw new Exception("Static route crosses a disconnected floor or has an invalid portal/distance.");
            // Generate actual binary sidecars from a compressed detailed
            // mesh and check that all reachable polygons (not just exit
            // targets) have a tree parent, while a separate floor does not.
            var detailed=new Surface(linked.Vertices,linked.Polygons)
            {
                Detail=linked.Polygons.Select(p=>new SurfaceDetail(p.Corners.Select(k=>linked.Vertices[k]).ToArray(),[0,1,2])).ToArray()
            };
            foreach(var surface in new[]{linked,detailed})
            {
                var ids=new[]{0,0,2};
                var probe=new WorldAudit.GateProbe(surface,ids,default);
                var random=new Random(7);
                for(int i=0;i<1000;i++)
                {
                    Vector3 pt=new((float)random.NextDouble()*80-40,(float)random.NextDouble()*80-40,i%8);
                    if(i==0)pt=new(1,1,5);
                    if(i==1)pt=new(4,4,0);
                    if(!probe.At(pt).SequenceEqual(WorldAudit.Probe(surface,ids,pt)))
                        throw new Exception("Spatial probe changed exact-floor results.");
                }
            }
            // Large polygons use the conservative global bucket and still
            // participate in deterministic height ties.
            var wide=new Surface([new(-500,0,0),new(500,0,0),new(0,500,0),
                new(0,0,1),new(1,0,1),new(0,1,1)],
                [new([0,1,2],[-1,-1,-1]),new([3,4,5],[-1,-1,-1])]);
            var wp=new WorldAudit.GateProbe(wide,[0,1],default);
            var edge=new Vector3(.1f,.1f,.5f);
            if(!wp.At(edge).SequenceEqual(WorldAudit.Probe(wide,[0,1],edge)))throw new Exception("Global probe order");
            string source=Path.Combine(root,"detail.pnav"),prefix=Path.Combine(root,"endpoint");
            using(var memory=new MemoryStream())
            {
                Cache.Write(memory,detailed);File.WriteAllBytes(source,PNavCodec.Encode(memory.ToArray(),CompressionProfile.Fast));
            }
            if(!EndpointIndex.WriteLocator(prefix,detailed,source,123,default))throw new Exception("Compressed endpoint locator absent.");
            var detailBuilder=new GateRouteBuilder(detailed,default);
            var entrance=new GateRouteBuilder.Endpoint(1,new(1,1,0),[0]);
            _=detailBuilder.Build(entrance,Array.Empty<GateRouteBuilder.Endpoint>(),default,
                (parent,portals,closed)=>EndpointIndex.WriteTree(prefix,123,entrance,parent,portals,closed,default)).ToArray();
            using(var tree=new BinaryReader(File.OpenRead(prefix+"-c1.pnt")))
            {
                if(!tree.ReadBytes(4).SequenceEqual("PNT1"u8.ToArray())||tree.ReadUInt32()!=123||tree.ReadUInt32()!=1||tree.ReadUInt32()!=3)
                    throw new Exception("Invalid endpoint tree header.");
                tree.BaseStream.Position=28;
                if(tree.ReadUInt16()!=0)throw new Exception("Expected entrance root.");
                tree.BaseStream.Position=42;
                if(tree.ReadUInt16()!=0||tree.ReadSingle()!=4||tree.ReadSingle()!=4)throw new Exception("Expected reciprocal portal.");
                tree.BaseStream.Position=56;
                if(tree.ReadUInt16()!=ushort.MaxValue)throw new Exception("Disconnected floor included.");
            }
            using(var locator=new BinaryReader(File.OpenRead(prefix+".pne")))
            {
                if(!locator.ReadBytes(4).SequenceEqual("PNE1"u8.ToArray())||locator.ReadUInt32()!=123||
                    locator.ReadUInt32()!=new FileInfo(source).Length||locator.ReadUInt32()!=EndpointIndex.CompressedIdentity(source)!.Value.Signature||
                    locator.ReadUInt32()!=3)throw new Exception("Invalid endpoint locator header.");
            }
            // The 16-yalm catalog crossing uses the same exact-floor and
            // trajectory checks as shorter crossings; no baking required.
            string extra=Path.Combine(modules,"zone_lines_extended.lua");
            File.WriteAllText(extra,"return {\n{2,3,2,2,0,18,2,2,2},\n{3,2,2,2,0,4,2,2,2},\n}\n");
            WorldAudit.Run(root,data,report,progress);
            var updated=File.ReadAllLines(index);
            long hash=0;
            foreach(byte b in File.ReadAllBytes(extra)) hash=(hash*31+b)%2147483647;
            if(!updated.Contains(baseHash) || !updated.Contains($"extended\t{hash}") ||
               !updated.Contains("2\tc1\tc2") || !updated.Contains("2\tc1\tc3") ||
               !updated.Contains("2\tc4\tc2") || !updated.Contains("3\tc3\tc4"))
                throw new Exception("Supplemental catalog IDs or connectivity incorrect.");
            // Envelope conversion must not change the generated world index.
            foreach(string file in Directory.EnumerateFiles(data,"*.pnav"))
            {
                var raw=File.ReadAllBytes(file);
                var optimized=PNavCodec.Encode(raw,CompressionProfile.Compact);
                if(!PNavCodec.IsEnvelope(optimized)) throw new Exception("Expected compressed audit fixture.");
                File.WriteAllBytes(file,optimized);
            }
            WorldAudit.Run(root,data,report,progress);
            if(!File.ReadAllLines(index).SequenceEqual(updated))
                throw new Exception("Compression changed world connectivity or fingerprints.");
            var current=File.ReadAllText(index);
            try
            {
                WorldAudit.Run(root,data,report,progress,true,new CancellationToken(true));
                throw new Exception("Expected cancellation.");
            }
            catch(OperationCanceledException){}
            if(File.ReadAllText(index)!=current)throw new Exception("Cancelled audit replaced valid index.");
            try
            {
                WorldAudit.Run(root,data,index,progress);
                throw new Exception("Expected index collision rejection.");
            }
            catch(InvalidOperationException){}
            if(File.ReadAllText(index)!=current)throw new Exception("Report overwrote active index.");
            Console.WriteLine("Base, supplemental and compressed world-index, gate routes and cancellation checks passed.");
        }
        finally
        {
            if(Directory.Exists(root)) Directory.Delete(root,true);
        }
    }
}
