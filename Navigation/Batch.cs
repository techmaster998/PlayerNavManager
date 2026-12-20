using System.Globalization;

namespace PlayerNavManager.Navigation;

internal sealed record BatchItem(string File,string? Output,string Status,bool Upgrade=false);

internal static class Batch
{
    private static readonly Dictionary<int,string> Labels=new();
    private static readonly Dictionary<string,int> Names=ReadNames();
    private static string Key(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private static Dictionary<string,int> ReadNames()
    {
        using var input=new StreamReader(typeof(Batch).Assembly.GetManifestResourceStream("Zones.txt")!);
        var names=new Dictionary<string,int>();
        while(input.ReadLine() is string line)
        {
            var pair=line.Split('|');
            int id=int.Parse(pair[0],CultureInfo.InvariantCulture);
            Labels[id]=pair[1];
            string name=Key(pair[1]);
            if(!names.TryAdd(name,id)) names[name]=0;
            names[pair[0]]=id;
        }
        return names;
    }

    internal static string FileName(int id) => $"{Labels[id]} - {id}.pnav";
    internal static string Suggest(string name)
    {
        string stem=Path.GetFileNameWithoutExtension(name);
        int id=Match(stem);
        return id==0 ? stem+".pnav" : FileName(id);
    }

    internal static int Match(string name)
    {
        int suffix=name.LastIndexOf(" - ",StringComparison.Ordinal);
        if(suffix>0 && int.TryParse(name[(suffix+3)..],out int embedded) &&
           Labels.TryGetValue(embedded,out var label) && Key(label)==Key(name[..suffix])) return embedded;
        if(name.All(char.IsAsciiDigit) && int.TryParse(name,out int n))
            return Names.GetValueOrDefault(n.ToString(CultureInfo.InvariantCulture));
        var key=Key(name);
        if(key.All(char.IsAsciiDigit)) return 0;
        return Names.GetValueOrDefault(key);
    }

    internal static BatchItem[] Scan(string input,string output,bool upgrade=false)
    {
        if(!Directory.Exists(input) || !Directory.Exists(output))
            throw new DirectoryNotFoundException("Save existing OBJ and PNAV folders on Installation first.");
        var files=Directory.EnumerateFiles(input)
            .Where(f=>Path.GetExtension(f).Equals(".obj",StringComparison.OrdinalIgnoreCase))
            .OrderBy(f=>f,StringComparer.OrdinalIgnoreCase)
            .Select(f=>(File:f,Id:Match(Path.GetFileNameWithoutExtension(f)))).ToArray();
        var counts=files.GroupBy(f=>f.Id).ToDictionary(g=>g.Key,g=>g.Count());
        return files.Select(f=>{
            if(f.Id==0) return new BatchItem(f.File,null,"Unknown name");
            string target=Path.Combine(output,FileName(f.Id));
            string legacy=Path.Combine(output,$"{f.Id}.pnav");
            string status=counts[f.Id]>1 ? "Duplicate zone" : File.Exists(target) ? "Already exists" : File.Exists(legacy) ? "Numeric file exists" : "Ready";
            if(upgrade && counts[f.Id]==1 && (File.Exists(target)||File.Exists(legacy)))
            {
                string existing=File.Exists(target)?target:legacy;
                if(IsV1(existing)) return new BatchItem(f.File,existing,"Ready",true);
            }
            return new BatchItem(f.File,target,status);
        }).ToArray();
    }

    private static bool IsV1(string path)
    {
        try { using var r=new BinaryReader(PNavCodec.OpenPayload(path)); return r.ReadBytes(4).AsSpan().SequenceEqual("PNAV"u8) && r.ReadUInt16()==1; }
        catch(IOException) { return false; }
        catch(InvalidDataException) { return false; }
        catch(UnauthorizedAccessException) { return false; }
    }

    internal static string Bake(BatchItem item,Settings config,BakeProfile? profile=null)
    {
        var probe=profile==null?null:new BakeProbe(profile,Path.GetFileName(item.File));
        string outcome="Failed";
        try { return Execute(); }
        catch(Exception ex) { outcome="Failed: "+ex.Message; throw; }
        finally { probe?.End(outcome); }
        string Execute()
        {
        if(item.Status!="Ready" || item.Output==null) throw new InvalidOperationException("Not queued.");
        if(item.Upgrade && (!config.Detail || !IsV1(item.Output))) return outcome="Upgrade skipped";
        if(!item.Upgrade && File.Exists(item.Output)) return outcome="Already exists";
        probe?.Mark("ZONE_START",$"source_bytes={new FileInfo(item.File).Length}; upgrade={item.Upgrade}");
        var source=Source.Load(item.File);
        probe?.Mark("OBJ_LOAD",$"triangles={source.Faces.Length/3}; vertices={source.Vertices.Length/3}");
        var mesh=Baker.Build(source,config,probe);
        string temp=item.Output+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {
                Cache.Write(stream,mesh);
                probe?.Mark("EXPORT",$"bytes={stream.Length}; version={(mesh.Detail==null?1:2)}");
                if(stream.Length>(mesh.Detail==null?2_000_000:64_000_000)) throw new InvalidDataException("Exceeds addon size limit.");
                stream.Position=0;
                Cache.Read(stream);
                probe?.Mark("VALIDATE");
            }
            if(item.Upgrade && !IsV1(item.Output)) return "Upgrade skipped";
            File.Move(temp,item.Output,item.Upgrade);
            probe?.Mark("PUBLISH");
            return outcome=$"Saved · {mesh.Polygons.Length:N0} polygons";
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
