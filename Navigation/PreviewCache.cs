using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PlayerNavManager.Navigation;

internal static class PreviewCache
{
    const long Budget=512L*1024*1024;
    const int MaxValues=60_000_000;
    internal static (Source Input,Surface Output,string Note) Open(string path,Settings settings,bool refresh=false,string? folder=null)
    {
        // Keep the source read-only during fingerprinting and parsing on Windows.
        using var file=File.OpenRead(path);
        folder??=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PlayerNavManager","PreviewCache");
        using var key=new MemoryStream();
        using var w=new BinaryWriter(key);
        w.Write("preview-v1");
        w.Write(typeof(Baker).Assembly.ManifestModule.ModuleVersionId.ToByteArray());
        w.Write(SHA256.HashData(file));
        w.Write(settings.Cell);w.Write(settings.Radius);w.Write(settings.Height);
        w.Write(settings.Climb);w.Write(settings.Slope);w.Write(settings.Reverse);w.Write(settings.FilterLayers);w.Write(settings.Detail);
        var id=SHA256.HashData(key.ToArray());
        string entry=Path.Combine(folder,Convert.ToHexString(id)+".preview");
        if(!refresh && File.Exists(entry))
        {
            try
            {
                var hit=Read(entry,id,Path.GetFileName(path),settings);
                try { File.SetLastWriteTimeUtc(entry,DateTime.UtcNow); }
                catch(Exception e) when(Optional(e)) {}
                return (hit.Input,hit.Output,"Loaded from cache");
            }
            catch(Exception e) when(Optional(e)) { /* Rebuild missing or damaged entries. */ }
        }
        var input=Source.Load(path);
        var output=Baker.Build(input,settings);
        if(input.Vertices.Length>MaxValues || input.Faces.Length>MaxValues)
            return (input,output,"Preview too large to cache");
        try
        {
            Directory.CreateDirectory(folder);
            string temp=entry+"."+Guid.NewGuid()+".tmp";
            try
            {
                using(var f=File.Create(temp))
                {
                    f.Write(id);
                    f.Write(new byte[32]);
                    using(var zip=new BrotliStream(f,CompressionLevel.Fastest,true))
                    {
                        using var writer=new BinaryWriter(zip);
                        writer.Write(input.Vertices.Length);writer.Write(input.Faces.Length);
                        writer.Write(output.BakeResolution!.Value.Cell);
                        writer.Write(output.BakeResolution.Value.Vertical);
                        zip.Write(MemoryMarshal.AsBytes(input.Vertices.AsSpan()));
                        zip.Write(MemoryMarshal.AsBytes(input.Faces.AsSpan()));
                        Cache.Write(zip,output);
                    }
                    f.Position=64;
                    var hash=SHA256.HashData(f);
                    f.Position=32;f.Write(hash);
                }
                File.Move(temp,entry,true);
            }
            finally { File.Delete(temp); }
            long size=0;
            foreach(var item in new DirectoryInfo(folder).GetFiles("*.preview").OrderByDescending(p=>p.LastWriteTimeUtc))
            {
                size+=item.Length;
                if(size>Budget) item.Delete();
            }
            return (input,output,"Baked and cached");
        }
        catch(Exception e) when(Optional(e)) { return (input,output,"Cache unavailable · preview ready"); }
    }
    static bool Optional(Exception e)=>e is IOException or UnauthorizedAccessException or InvalidDataException;
    static (Source Input,Surface Output) Read(string entry,byte[] id,string name,Settings settings)
    {
        using var f=File.OpenRead(entry);
        using var header=new BinaryReader(f);
        if(f.Length>Budget || !header.ReadBytes(32).SequenceEqual(id) ||
           !header.ReadBytes(32).SequenceEqual(SHA256.HashData(f))) throw new InvalidDataException();
        f.Position=64;
        using var zip=new BrotliStream(f,CompressionMode.Decompress);
        using var r=new BinaryReader(zip);
        int nv=r.ReadInt32(),nf=r.ReadInt32();
        float cell=r.ReadSingle(),height=r.ReadSingle();
        if(nv is <9 or >MaxValues || nf is <3 or >MaxValues || nv%3!=0 || nf%3!=0 ||
            !(cell>0 && cell<=2 && height>0 && height<=.25f)) throw new InvalidDataException();
        var input=new Source(name,new float[nv],new int[nf]);
        zip.ReadExactly(MemoryMarshal.AsBytes(input.Vertices.AsSpan()));
        zip.ReadExactly(MemoryMarshal.AsBytes(input.Faces.AsSpan()));
        if(input.Faces.Any(i=>(uint)i>=nv/3) || input.Vertices.Any(v=>!float.IsFinite(v) || Math.Abs(v)>100000))
            throw new InvalidDataException();
        using var stream=new MemoryStream(r.ReadBytes(64_000_001));
        if(stream.Length>64_000_000 || zip.ReadByte()!=-1) throw new InvalidDataException("Preview mesh too large.");
        var mesh=Cache.Read(stream);
        return (input,new Surface(mesh.Vertices,mesh.Polygons) {
            Detail=mesh.Detail,Input=settings.FilterLayers?CollisionLayers.ForBake(input):input,BakeResolution=(cell,height) });
    }
}
