namespace PlayerNavManager.Navigation;

// Offline endpoint simulator. The runtime Lua solver remains the actual game
// routing authority; these same objectives provide a Manager-side crosscheck.
internal static class TransportationSimulation
{
    internal sealed record Profile(int Gil,int Tabs,bool Discount,HashSet<string> Unlocked,int GilPerMinute=200,int GilPerTab=20);
    internal sealed record Step(string From,string To,string Kind,double Seconds,int Gil,int Tabs);
    internal sealed record Result(double Time,int Gil,int Tabs,Step[] Steps,int Expanded);
    private sealed class Label(string id,double time,int gil,int tabs,Label? previous=null,Step? step=null)
    {
        internal string Id=id;internal double Time=time;internal int Gil=gil,Tabs=tabs;internal Label? Previous=previous;
        internal Step? Step=step;internal bool Dead;
    }
    internal static Result? Plan(TransportationBake.Graph graph,IReadOnlyDictionary<string,TransportationLocation> locations,string start,string goal,Profile p,string mode,CancellationToken cancel=default)
    {
        if(!graph.Nodes.ContainsKey(start)||!graph.Nodes.ContainsKey(goal)||p.Gil<0||p.Tabs<0||p.GilPerMinute<=0||p.GilPerTab<0||
            mode is not ("fastest" or "cheapest" or "balanced"))throw new ArgumentException("Invalid simulation request.");
        var adjacency=graph.Edges.ToLookup(e=>e.From);
        var networks=locations.Values.Where(a=>graph.Nodes.ContainsKey(a.Id)&&p.Unlocked.Contains(a.Id)).ToLookup(a=>a.Kind);
        var labels=new Dictionary<string,List<Label>>();var queue=new PriorityQueue<Label,(double,double,int)>();
        int serial=0,expanded=0;
        static bool Dominates(Label a,Label b)=>a.Time<=b.Time&&a.Gil<=b.Gil&&a.Tabs<=b.Tabs;
        void Push(Label x)
        {
            if(!labels.TryGetValue(x.Id,out var row))labels[x.Id]=row=new();
            if(row.Any(a=>Dominates(a,x)))return;
            foreach(var a in row.Where(a=>Dominates(x,a)))a.Dead=true;
            row.RemoveAll(a=>a.Dead);row.Add(x);
            double cost=x.Gil+(double)x.Tabs*p.GilPerTab;
            var priority=mode switch{"fastest"=>(x.Time,cost),"cheapest"=>(cost,x.Time),_=>(x.Time+cost*60/p.GilPerMinute,x.Time)};
            queue.Enqueue(x,(priority.Item1,priority.Item2,serial++));
        }
        void Add(Label x,Step edge)
        {
            long gil=(long)x.Gil+edge.Gil,tabs=(long)x.Tabs+edge.Tabs;
            if(gil<=p.Gil&&tabs<=p.Tabs)Push(new(edge.To,x.Time+edge.Seconds,(int)gil,(int)tabs,x,edge));
        }
        Push(new(start,0,0,0));
        while(queue.TryDequeue(out var x,out _))
        {
            if(x.Dead)continue;
            cancel.ThrowIfCancellationRequested();expanded++;
            if(x.Id==goal)
            {
                var list=new List<Step>();var a=x;
                while(a.Step!=null){list.Add(a.Step);a=a.Previous!;}list.Reverse();
                return new(x.Time,x.Gil,x.Tabs,list.ToArray(),expanded);
            }
            if(expanded>50000||serial>150000)throw new InvalidOperationException("Simulation search budget exceeded.");
            foreach(var e in adjacency[x.Id])Add(x,new(e.From,e.To,e.Kind,e.Kind=="walk"?e.Cost/4.5:e.Cost,0,0));
            if(!locations.TryGetValue(x.Id,out var source)||!p.Unlocked.Contains(x.Id))continue;
            foreach(var target in networks[source.Kind])
            {
                if(source.Id==target.Id||(source.Zone==target.Zone&&
                    (source.Kind=="sg"||System.Numerics.Vector2.Distance(new(source.Candidate.X,source.Candidate.Y),new(target.Candidate.X,target.Candidate.Y))<=10)))continue;
                double seconds=source.Zone==target.Zone?10:18;
                if(source.Kind=="hp")
                {
                    int price=source.Group>0&&source.Group==target.Group?0:target.Gil;
                    Add(x,new(source.Id,target.Id,"hp",seconds,p.Discount?price/5:price,0));
                }
                else
                {
                    Add(x,new(source.Id,target.Id,"sg",seconds,p.Discount?200:1000,0));
                    Add(x,new(source.Id,target.Id,"sg",seconds,0,p.Discount?10:50));
                }
            }
        }
        return null;
    }
}
