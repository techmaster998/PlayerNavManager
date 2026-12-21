using PlayerNavManager.Navigation;
using System.Numerics;
internal static class TransportationChecks
{
    internal static void Run()
    {
        var root=Path.Combine(Path.GetTempPath(),"PN-transport-"+Guid.NewGuid().ToString("N"));
        try
        {
            var modules=Directory.CreateDirectory(Path.Combine(root,"modules")).FullName;
            var data=Directory.CreateDirectory(Path.Combine(root,"data")).FullName;
            File.WriteAllText(Path.Combine(modules,"zone_lines.lua"),"return {\n{1,2,1,1,0,3,1,1,1},\n{2,1,1,1,0,3,1,1,1},\n}\n");
            string catalog=Path.Combine(modules,"transport-locations.tsv");
            File.WriteAllText(catalog,"PNLOC1\nhp:0\thp\t0\t32\t1\t1\t10\t0\t1\t500\t5\t5\t0\tsuperwarp\tHome Point 1\nsg:1\tsg\t1\t97\t2\t1\t-1\t-1\t0\t1000\t2\t2\t0\ttopaz-candidate\tSurvival Guide\nhp:1\thp\t1\t33\t1\t2\t11\t0\t1\t500\t5\t5\t99\tsuperwarp\tWrong floor\nsg:2\tsg\t2\t98\t3\t1\t-1\t-1\t0\t1000\t2\t2\t-4\ttopaz-candidate\tMirror fixture\n");
            var surface=new Surface([new(0,0,0),new(20,0,0),new(0,20,0)],[new([0,1,2],[-1,-1,-1])]);
            foreach(int z in new[]{1,2}){using var f=File.Create(Path.Combine(data,z+".pnav"));Cache.Write(f,surface);}
            var raised=new Surface([new(0,0,4),new(20,0,4),new(0,20,4)],[new([0,1,2],[-1,-1,-1])]);
            using(var f=File.Create(Path.Combine(data,"3.pnav")))Cache.Write(f,raised);
            var before=File.ReadAllBytes(Path.Combine(data,"1.pnav"));
            string world=Path.Combine(data,"world-index.tsv");File.WriteAllText(world,"unchanged");
            TransportationBake.Build(root,data,new Progress<string>(),default);
            string path=Path.Combine(data,"transport-network.tsv");var graph=TransportationBake.ReadGraph(path);
            if(!graph.Nodes.ContainsKey("hp:0")||!graph.Nodes.ContainsKey("sg:1")||!graph.Nodes.ContainsKey("sg:2")||graph.Nodes["sg:2"].Point.Z!=4||graph.Nodes.ContainsKey("hp:1")||
               !graph.Edges.Any(e=>e.From=="hp:0"&&e.To=="g1e")||!graph.Edges.Any(e=>e.From=="g1e"&&e.To=="g1a"&&e.Kind=="cross")||
               !graph.Edges.Any(e=>e.From=="g1a"&&e.To=="sg:1"))throw new Exception("Transportation connectivity / floor test");
            if(!before.SequenceEqual(File.ReadAllBytes(Path.Combine(data,"1.pnav")))||File.ReadAllText(world)!="unchanged")
                throw new Exception("Transportation changed existing mesh or index.");
            byte[] original=File.ReadAllBytes(path);
            var report=TransportationBake.Build(root,data,new Progress<string>(),default);
            if(!report.Contains("3 unchanged reused")||!original.SequenceEqual(File.ReadAllBytes(path)))
                throw new Exception("Incremental graph failed.");
            var locs=TransportationCatalog.Read(catalog).ToDictionary(p=>p.Id);
            var result=TransportationSimulation.Plan(graph,locs,"hp:0","sg:1",new(0,0,false,new()),"cheapest");
            if(result==null||result.Gil!=0||result.Tabs!=0||result.Steps.All(e=>e.Kind!="cross"))throw new Exception("Offline walk simulation failed.");
            using var cancelled=new CancellationTokenSource();cancelled.Cancel();
            try{TransportationBake.Build(root,data,new Progress<string>(),cancelled.Token);throw new Exception("Cancellation ignored.");}catch(OperationCanceledException){}
            if(!original.SequenceEqual(File.ReadAllBytes(path)))throw new Exception("Cancelled build replaced graph.");
            File.AppendAllText(catalog,File.ReadAllLines(catalog)[1]+"\n");
            try{TransportationCatalog.Read(catalog);throw new Exception("Duplicate registry accepted.");}catch(InvalidDataException){}
            Console.WriteLine("Transportation catalog, directional graph, exact floor and atomic cancellation passed.");
        }
        finally{Directory.Delete(root,true);}
    }
}
