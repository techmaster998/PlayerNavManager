using System.Globalization;

namespace PlayerNavManager.Navigation;

// Read-only failure diagnostics. Connectivity is by OBJ vertex index, not welded position.
internal static class GeometryProfile
{
    private sealed class Component
    {
        internal int Faces;
        internal float MinX=float.PositiveInfinity, MinY=float.PositiveInfinity, MinZ=float.PositiveInfinity;
        internal float MaxX=float.NegativeInfinity, MaxY=float.NegativeInfinity, MaxZ=float.NegativeInfinity;
        internal void Add(float[] v,int i)
        {
            int p=i*3;
            MinX=Math.Min(MinX,v[p]); MaxX=Math.Max(MaxX,v[p]);
            MinY=Math.Min(MinY,v[p+1]); MaxY=Math.Max(MaxY,v[p+1]);
            MinZ=Math.Min(MinZ,v[p+2]); MaxZ=Math.Max(MaxZ,v[p+2]);
        }
        internal string Describe()=>FormattableString.Invariant(
            $"faces={Faces}; x={MinX:R}..{MaxX:R}; y={MinY:R}..{MaxY:R}; z={MinZ:R}..{MaxZ:R}");
    }

    internal static void Report(float[] v,int[] f,Action<string,string> emit)
    {
        int n=v.Length/3;
        var parent=new int[n];
        var size=new int[n];
        for(int i=0;i<n;i++) { parent[i]=i; size[i]=1; }
        int Root(int i)
        {
            while(parent[i]!=i) { parent[i]=parent[parent[i]]; i=parent[i]; }
            return i;
        }
        void Join(int a,int b)
        {
            a=Root(a); b=Root(b);
            if(a==b) return;
            if(size[a]<size[b]) (a,b)=(b,a);
            parent[b]=a; size[a]+=size[b];
        }
        for(int i=0;i<f.Length;i+=3) { Join(f[i],f[i+1]); Join(f[i],f[i+2]); }
        var components=new Dictionary<int,Component>();
        var bands=new SortedDictionary<int,int>();
        int degenerate=0;
        for(int i=0;i<f.Length;i+=3)
        {
            int a=f[i],b=f[i+1],c=f[i+2],root=Root(a);
            if(!components.TryGetValue(root,out var part)) components[root]=part=new();
            part.Faces++; part.Add(v,a); part.Add(v,b); part.Add(v,c);
            int band=(int)Math.Floor(((double)v[a*3+1]+v[b*3+1]+v[c*3+1])/75);
            bands[band]=bands.GetValueOrDefault(band)+1;
            if(a==b || b==c || a==c) degenerate++;
        }
        var bounds=DirectRecast.Bounds(v);
        emit("GEOMETRY_SUMMARY",FormattableString.Invariant(
            $"vertices={n}; faces={f.Length/3}; components={components.Count}; repeated_index_faces={degenerate}; x={bounds.Min.X:R}..{bounds.Max.X:R}; y={bounds.Min.Y:R}..{bounds.Max.Y:R}; z={bounds.Min.Z:R}..{bounds.Max.Z:R}; connectivity=index"));
        var selected=components.Values.OrderByDescending(c=>c.Faces).Take(12)
            .Concat(components.Values.OrderBy(c=>c.MinY).Take(3))
            .Concat(components.Values.OrderByDescending(c=>c.MaxY).Take(3))
            .Concat(components.Values.OrderByDescending(c=>c.MaxX-c.MinX).Take(3))
            .Concat(components.Values.OrderByDescending(c=>c.MaxZ-c.MinZ).Take(3)).Distinct();
        foreach(var c in selected) emit("GEOMETRY_COMPONENT",c.Describe());
        foreach(var band in bands)
            emit("GEOMETRY_ELEVATION",FormattableString.Invariant(
                $"y_min={band.Key*25}; y_max_exclusive={(band.Key+1)*25}; centroid_faces={band.Value}"));
    }
}
