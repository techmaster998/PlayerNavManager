using System.Buffers.Binary;

namespace PlayerNavManager.Navigation;

// Local, read-only map metadata. Match the installed client's 14-byte map
// records against known file IDs instead of relying on a DLL version/address.
// Record layout documented by boussole (loonsies/boussole, src/map.lua).
internal static class GameMapProjection
{
    internal sealed record Projection(int Zone,int Map,int Scale,int X,int Y,int MapCount);
    internal static Projection[] Extract(byte[] data,MapFileId[] catalog,CancellationToken cancel)
    {
        var known=catalog.ToDictionary(r=>(r.Zone,r.Map));
        var counts=catalog.GroupBy(r=>r.Zone).ToDictionary(g=>g.Key,g=>g.Count());
        var matches=new List<(int Offset,Projection P)>();
        for(int i=0;i<=data.Length-14;i++)
        {
            if((i&65535)==0)cancel.ThrowIfCancellationRequested();
            int zone=BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i,2)),map=data[i+2];
            if(!known.TryGetValue((zone,map),out var row))continue;
            int basis=(data[i+4]&15) switch{0=>5312,1=>53295,2=>54295,_=>-1};
            int scale=Math.Abs((int)(sbyte)data[i+5]);
            if(basis<0||scale==0||basis+BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i+8,2))!=row.FileId)continue;
            matches.Add((i,new(zone,map,scale,BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(i+10,2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(i+12,2)),counts[zone])));
        }
        // Require numerous consistent catalog anchors on one table stride.
        var clusters=new List<List<(int Offset,Projection P)>>();
        foreach(var group in matches.GroupBy(m=>m.Offset%14))
        {
            var cluster=new List<(int Offset,Projection P)>();
            foreach(var match in group)
            {
                if(cluster.Count>0&&match.Offset-cluster[^1].Offset>14*512)
                {clusters.Add(cluster);cluster=new();}
                cluster.Add(match);
            }
            if(cluster.Count>0)clusters.Add(cluster);
        }
        var ranked=clusters.Select(c=>c.Select(m=>m.P).GroupBy(p=>(p.Zone,p.Map))
            .Where(g=>g.Distinct().Count()==1).Select(g=>g.First()).ToArray())
            .OrderByDescending(c=>c.Length).ToArray();
        if(ranked.Length==0||ranked[0].Length<32||(ranked.Length>1&&ranked[1].Length*2>=ranked[0].Length))return [];
        return ranked[0].OrderBy(p=>p.Zone).ThenBy(p=>p.Map).ToArray();
    }
    internal static string CachePath(string destination)=>Path.Combine(destination,"projections.tsv");
    internal static void Import(string game,string destination,MapFileId[] catalog,CancellationToken cancel)
    {
        string path=CachePath(destination),dll=Path.Combine(game,"FFXiMain.dll");
        if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Projection cache is a file link.");
        Projection[] rows=[];
        try
        {
            var info=new FileInfo(dll);
            if(info.Exists&&info.Length<=64*1024*1024)
                rows=Extract(File.ReadAllBytes(dll),catalog,cancel);
        }
        catch(IOException){} catch(UnauthorizedAccessException){}
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var writer=new StreamWriter(tmp))
            {
                writer.WriteLine("PMAPATLAS1");
                foreach(var p in rows)
                    writer.WriteLine(FormattableString.Invariant($"{p.Zone}\t{p.Map}\t{p.Scale}\t{p.X}\t{p.Y}\t{p.MapCount}"));
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp,path,true);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static int Count(string destination)
    {
        string path=CachePath(destination);
        return File.Exists(path)?Math.Max(0,File.ReadLines(path).Count()-1):0;
    }
    internal const int TileSize=192;
    internal static bool ValidTile(string path)
    {
        if(!File.Exists(path)||new FileInfo(path).Length!=TileSize*TileSize*3+5)return false;
        using var stream=File.OpenRead(path);
        Span<byte> magic=stackalloc byte[5];
        stream.ReadExactly(magic);return magic.SequenceEqual("PNAT1"u8);
    }
    internal static void WriteTile(string path,GameMapImage image,CancellationToken cancel)
    {
        if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Atlas tile is a file link.");
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(tmp,FileMode.CreateNew))
            {
                output.Write("PNAT1"u8);
                byte[] row=new byte[TileSize*3];
                for(int y=0;y<TileSize;y++)
                {
                    cancel.ThrowIfCancellationRequested();
                    for(int x=0;x<TileSize;x++)
                    {
                        int i=((y*image.Height/TileSize)*image.Width+x*image.Width/TileSize)*3;
                        row[x*3]=image.Rgb[i+2];row[x*3+1]=image.Rgb[i+1];row[x*3+2]=image.Rgb[i];
                    }
                    output.Write(row);
                }
            }
            File.Move(tmp,path,true);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
