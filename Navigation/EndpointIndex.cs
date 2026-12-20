using System.Numerics;
namespace PlayerNavManager.Navigation;

// Sparse exact-floor lookup into the original independently compressed PNAV
// blocks. No detail triangles are duplicated. Gate trees are on disk, not
// expanded into Lua tables or an all-pairs route matrix.
internal static class EndpointIndex
{
    internal static (long Length,int Signature)? CompressedIdentity(string path)
    {
        using var s=File.OpenRead(path);
        using var r=new BinaryReader(s);
        if(s.Length<8 || !r.ReadBytes(4).SequenceEqual("PNC1"u8.ToArray()))return null;
        uint raw=r.ReadUInt32();if(raw<10||raw>64000000)return null;
        long h=raw,remaining=raw;
        while(remaining>0)
        {
            if(s.Length-s.Position<12)return null;
            uint n=r.ReadUInt32(),stored=r.ReadUInt32(),adler=r.ReadUInt32();
            long size=stored&0x7fffffff;
            if(n!=Math.Min(65536,remaining)||size==0||size>n||s.Position+size>s.Length)return null;
            foreach(uint v in new[]{n,stored,adler})h=(h*31+v)%2147483647;
            s.Position+=size;remaining-=n;
        }
        return s.Position==s.Length?(s.Length,(int)h):null;
    }
    internal static string Base(string root,int zone,long hash,long catalog,long extended)
        => Path.Combine(root,$"{zone}-{hash}-{catalog}-{extended}");
    internal static void Atomic(string path,Action<BinaryWriter> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var w=new BinaryWriter(File.Create(temp)))write(w);File.Move(temp,path,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static bool WriteLocator(string prefix,Surface mesh,string source,long hash,CancellationToken cancel)
    {
        if(mesh.Detail==null||CompressedIdentity(source) is not {} identity)return false;
        var cells=new SortedDictionary<uint,List<int>>();
        int n=mesh.Polygons.Length;
        var bounds=new (float L,float R,float B,float T,uint Offset)[n];
        uint off=checked((uint)(10+12*mesh.Vertices.Length+mesh.Polygons.Sum(p=>1+4*p.Corners.Length)));
        long refs=0;
        for(int i=0;i<n;i++)
        {
            if((i&255)==0)cancel.ThrowIfCancellationRequested();
            var v=mesh.Polygons[i].Corners.Select(k=>mesh.Vertices[k]).ToArray();
            float l=v.Min(p=>p.X)-.002f,r=v.Max(p=>p.X)+.002f,b=v.Min(p=>p.Y)-.002f,t=v.Max(p=>p.Y)+.002f;
            bounds[i]=(l,r,b,t,off);
            var d=mesh.Detail[i];off=checked(off+(uint)(4+12*d.Vertices.Length+d.Triangles.Length));
            int x0=(int)Math.Floor(l/32),x1=(int)Math.Floor(r/32),y0=(int)Math.Floor(b/32),y1=(int)Math.Floor(t/32);
            refs+=(long)(x1-x0+1)*(y1-y0+1);if(refs>500000)return false;
            for(int x=x0;x<=x1;x++)for(int y=y0;y<=y1;y++)
            {
                uint key=checked((uint)(2147483648L+x*65536L+y));
                if(!cells.TryGetValue(key,out var list))cells[key]=list=new();
                list.Add(i);
            }
        }
        Atomic(prefix+".pne",w=>{
            w.Write("PNE1"u8);w.Write((uint)hash);w.Write((uint)identity.Length);w.Write((uint)identity.Signature);
            w.Write((uint)n);w.Write((uint)cells.Count);w.Write(off);
            uint offset=checked((uint)(28+12*cells.Count));
            foreach(var (key,list) in cells){w.Write(key);w.Write(offset);w.Write((uint)list.Count);offset+=checked((uint)(22*list.Count));}
            foreach(var list in cells.Values)foreach(int i in list)
            {
                cancel.ThrowIfCancellationRequested();var a=bounds[i];
                w.Write((ushort)i);w.Write(a.L);w.Write(a.R);w.Write(a.B);w.Write(a.T);w.Write(a.Offset);
            }
        });
        return true;
    }
    internal static void WriteTree(string prefix,long hash,GateRouteBuilder.Endpoint entry,int[] parent,Vector3[] portals,bool[] closed,CancellationToken cancel)
    {
        Atomic(prefix+$"-c{entry.Id}.pnt",w=>{
            w.Write("PNT1"u8);w.Write((uint)hash);w.Write((uint)entry.Id);w.Write((uint)parent.Length);
            w.Write(entry.Point.X);w.Write(entry.Point.Y);w.Write(entry.Point.Z);
            for(int i=0;i<parent.Length;i++)
            {
                if((i&1023)==0)cancel.ThrowIfCancellationRequested();
                w.Write(closed[i]?(ushort)(parent[i]<0?i:parent[i]):ushort.MaxValue);
                w.Write(portals[i].X);w.Write(portals[i].Y);w.Write(portals[i].Z);
            }
        });
    }
}
