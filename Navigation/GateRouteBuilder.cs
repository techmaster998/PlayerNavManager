using System.Numerics;

namespace PlayerNavManager.Navigation;

// Offline static corridors only. The addon still chooses route combinations,
// binds the actual arrival/exit and can replan around live obstructions.
internal sealed class GateRouteBuilder
{
    internal sealed record Endpoint(int Id, Vector3 Point, int[] Polygons);
    internal sealed record Waypoint(Vector3 Point,int Poly);
    internal sealed record PathResult(int Entry,int Exit,Vector3 Origin,Waypoint[] Route,double Distance);
    private sealed record Link(int To,Vector3 Portal,double Cost);
    private readonly Surface mesh;
    private readonly Link[][] neighbors;
    internal GateRouteBuilder(Surface mesh,CancellationToken cancel)
    {
        this.mesh=mesh;
        neighbors=new Link[mesh.Polygons.Length][];
        for(int i=0;i<mesh.Polygons.Length;i++)
        {
            if((i&1023)==0)cancel.ThrowIfCancellationRequested();
            var p=mesh.Polygons[i];var links=new List<Link>();
            for(int k=0;k<p.Links.Length;k++)
            {
                int j=p.Links[k];if(j<0||j>=mesh.Polygons.Length)continue;
                int a=p.Corners[k],b=p.Corners[(k+1)%p.Corners.Length];
                var other=mesh.Polygons[j];
                bool reciprocal=false;
                for(int q=0;q<other.Links.Length;q++)
                    if(other.Links[q]==i&&other.Corners[q]==b&&other.Corners[(q+1)%other.Corners.Length]==a)
                    {reciprocal=true;break;}
                if(!reciprocal)continue;
                var portal=(mesh.Vertices[a]+mesh.Vertices[b])*.5f;
                if(mesh.Detail!=null&&mesh.Detail[i].Sample(portal.X,portal.Y) is float h)portal.Z=h;
                double cost=Vector3.Distance(mesh.Centers[i],portal)+Vector3.Distance(mesh.Centers[j],portal);
                links.Add(new(j,portal,cost));
            }
            neighbors[i]=links.ToArray();
        }
    }
    private static double Horizontal(Vector3 a,Vector3 b)
        => Math.Sqrt(Math.Pow((double)a.X-b.X,2)+Math.Pow((double)a.Y-b.Y,2));
    // One multi-source Dijkstra per incoming gate, stopping when all
    // reachable destination polygons have been settled. No N^2 mesh loads.
    internal IEnumerable<PathResult> Build(Endpoint entry,IReadOnlyList<Endpoint> exits,CancellationToken cancel,Action<int[],Vector3[],bool[]>? tree=null)
    {
        int n=mesh.Polygons.Length;
        var cost=Enumerable.Repeat(double.PositiveInfinity,n).ToArray();
        var parent=Enumerable.Repeat(-1,n).ToArray();
        var portals=new Vector3[n];
        var closed=new bool[n];
        var targets=exits.SelectMany(e=>e.Polygons).ToHashSet();
        var remaining=new HashSet<int>(targets);
        var queue=new PriorityQueue<int,(double Cost,int Poly)>();
        foreach(int p in entry.Polygons)
        {
            if(p<0||p>=n)continue;
            // Endpoint-to-center is included to pick between coincident
            // start polygons; links use the live planner's portal costs.
            cost[p]=Vector3.Distance(entry.Point,mesh.Centers[p]);
            queue.Enqueue(p,(cost[p],p));
        }
        int steps=0;
        while((tree!=null||remaining.Count>0)&&queue.TryDequeue(out int current,out _))
        {
            if((steps++&1023)==0)cancel.ThrowIfCancellationRequested();
            if(closed[current])continue;
            closed[current]=true;remaining.Remove(current);
            foreach(var link in neighbors[current])
            {
                double next=cost[current]+link.Cost;
                if(closed[link.To]||next>=cost[link.To])continue;
                cost[link.To]=next;parent[link.To]=current;portals[link.To]=link.Portal;
                queue.Enqueue(link.To,(next,link.To));
            }
        }
        tree?.Invoke(parent,portals,closed);
        foreach(var exit in exits)
        {
            cancel.ThrowIfCancellationRequested();
            int goal=-1;double score=double.PositiveInfinity;
            foreach(int p in exit.Polygons)
            {
                if(!closed[p])continue;
                double c=cost[p]+Vector3.Distance(mesh.Centers[p],exit.Point);
                if(c<score){goal=p;score=c;}
            }
            if(goal<0)continue;
            var route=new List<Waypoint>{new(exit.Point,goal)};
            int current=goal;
            while(parent[current]>=0)
            {
                route.Add(new(portals[current],parent[current]));current=parent[current];
                if(route.Count>n)throw new InvalidDataException("Cyclic gate route.");
            }
            // Keep the reverse waypoint stack expected by PlayerNav.
            // Bound unusually detailed paths; those retain runtime fallback.
            if(route.Count>8192)continue;
            var prev=entry.Point;double distance=0;
            for(int k=route.Count-1;k>=0;k--)
            {distance+=Horizontal(prev,route[k].Point);prev=route[k].Point;}
            if(double.IsFinite(distance))yield return new(entry.Id,exit.Id,entry.Point,route.ToArray(),distance);
        }
    }

    internal static void WriteZone(string directory,int zone,long hash,long catalog,long extended,
        IEnumerable<PathResult> paths,StreamWriter index,CancellationToken cancel)
    {
        Directory.CreateDirectory(directory);
        string destination=System.IO.Path.Combine(directory,$"{zone}-{hash}-{catalog}-{extended}.tsv");
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var writer=new StreamWriter(temp))
            {
                writer.WriteLine(FormattableString.Invariant($"PNROUTE1\t{zone}\t{hash}\t{catalog}\t{extended}"));
                foreach(var p in paths)
                {
                    cancel.ThrowIfCancellationRequested();
                    writer.Write(FormattableString.Invariant($"c{p.Entry}\tc{p.Exit}\t{p.Distance:R}\t{p.Origin.X:R},{p.Origin.Y:R},{p.Origin.Z:R}"));
                    foreach(var q in p.Route)
                        writer.Write(FormattableString.Invariant($"\t{q.Poly},{q.Point.X:R},{q.Point.Y:R},{q.Point.Z:R}"));
                    writer.WriteLine();
                    index.WriteLine(FormattableString.Invariant($"route\t{zone}\tc{p.Entry}\tc{p.Exit}\t{p.Distance:R}"));
                }
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(temp,destination,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
