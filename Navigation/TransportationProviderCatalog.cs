using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
namespace PlayerNavManager.Navigation;

internal sealed record TransportationProvider(string Id,string Type,string Method,string NpcName,int NpcId,int Zone,Vector3? Candidate,int DestinationZone,string DestinationId,string Unlock,string Prerequisite,string Resource,double Amount,double Confidence,string EvidenceKind,string EvidenceRef,string Status,string ObservedUtc);
internal sealed record ObservedNpcSnapshot(string SnapshotId,string CapturedUtc,int Zone,uint EntityId,int EntityIndex,string Name,Vector3 Position,string Source,string EvidenceRef);

// PNPROV1 is intentionally separate from PNLOC1. Catalog evidence never proves live availability.
internal static class TransportationProviderCatalog
{
    static readonly HashSet<string> Types=["home_point","survival_guide","outpost","unity","voidwatch","adoulin_waypoint","geomagnetic_fount","abyssea_maw","abyssea_conflux","escha","teleport","recall","warp","airship","boat","mount","walk","other"];
    static readonly HashSet<string> Methods=["npc","object","spell","item","vehicle","mount","walk"];
    static readonly HashSet<string> Evidence=["none","retail_snapshot","trusted_dataset","manual_verified"];
    static readonly HashSet<string> Statuses=["candidate","verified","disabled"];
    static bool Finite(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z)&&Math.Abs(p.X)<100000&&Math.Abs(p.Y)<100000&&Math.Abs(p.Z)<100000;
    internal static TransportationProvider[] Read(string path)
    {
        using var r=File.OpenText(path);
        if(r.BaseStream.Length>4*1024*1024||r.ReadLine()!="PNPROV1")throw new InvalidDataException("Invalid provider catalog header.");
        var rows=new List<TransportationProvider>();var ids=new HashSet<string>(StringComparer.Ordinal);
        while(r.ReadLine() is string line)
        {
            var p=line.Split('\t');if(p.Length!=20||rows.Count>=10000)throw new InvalidDataException("Invalid provider catalog row.");
            int I(int n)=>int.Parse(p[n],CultureInfo.InvariantCulture);double D(int n)=>double.Parse(p[n],CultureInfo.InvariantCulture);
            Vector3? point=null;
            if(p[6].Length>0||p[7].Length>0||p[8].Length>0)
            {
                if(p[6].Length==0||p[7].Length==0||p[8].Length==0)throw new InvalidDataException("Partial provider coordinates.");
                point=new(float.Parse(p[6],CultureInfo.InvariantCulture),float.Parse(p[7],CultureInfo.InvariantCulture),float.Parse(p[8],CultureInfo.InvariantCulture));
                if(!Finite(point.Value))throw new InvalidDataException("Invalid provider coordinates.");
            }
            var a=new TransportationProvider(p[0],p[1],p[2],p[3],I(4),I(5),point,I(9),p[10],p[11],p[12],p[13],D(14),D(15),p[16],p[17],p[18],p[19]);
            if(!Regex.IsMatch(a.Id,@"^[a-z0-9][a-z0-9._:-]{1,95}$")||!Types.Contains(a.Type)||!Methods.Contains(a.Method)||a.NpcId< -1||a.Zone<1||a.Zone>999||a.DestinationZone is < -1 or >999||a.DestinationId.Length>128||a.Unlock.Length>256||a.Prerequisite.Length>512||a.Resource.Length>64||!double.IsFinite(a.Amount)||a.Amount<0||a.Amount>1e9||!double.IsFinite(a.Confidence)||a.Confidence<0||a.Confidence>1||!Evidence.Contains(a.EvidenceKind)||!Statuses.Contains(a.Status)||a.NpcName.Length>128||a.EvidenceRef.Length>512||a.ObservedUtc.Length>40||(a.Status=="verified"&&(a.Confidence<.8||a.EvidenceKind is "none" or "retail_snapshot"||a.EvidenceRef.Length==0))||!ids.Add(a.Id))
                throw new InvalidDataException("Invalid or duplicate provider record: "+a.Id);
            rows.Add(a);
        }
        return rows.ToArray();
    }
    internal static ObservedNpcSnapshot[] ReadSnapshots(string path)
    {
        using var r=File.OpenText(path);
        if(r.BaseStream.Length>16*1024*1024||r.ReadLine()!="PNOBS1")throw new InvalidDataException("Invalid observed-NPC snapshot header.");
        var rows=new List<ObservedNpcSnapshot>();var ids=new HashSet<string>(StringComparer.Ordinal);
        while(r.ReadLine() is string line)
        {
            var p=line.Split('\t');if(p.Length!=11||rows.Count>=100000)throw new InvalidDataException("Invalid NPC snapshot row.");
            int zone=int.Parse(p[2],CultureInfo.InvariantCulture),index=int.Parse(p[4],CultureInfo.InvariantCulture);uint entity=uint.Parse(p[3],CultureInfo.InvariantCulture);
            var pos=new Vector3(float.Parse(p[6],CultureInfo.InvariantCulture),float.Parse(p[7],CultureInfo.InvariantCulture),float.Parse(p[8],CultureInfo.InvariantCulture));
            if(!Regex.IsMatch(p[0],@"^[a-zA-Z0-9._:-]{3,128}$")||!DateTimeOffset.TryParse(p[1],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out _)||zone<1||zone>999||index<0||index>65535||!Finite(pos)||p[5].Length is <1 or >128||p[9] is not ("windower_entity" or "retail_capture" or "manual_observation")||p[10].Length is <1 or >512||!ids.Add(p[0]))throw new InvalidDataException("Invalid or duplicate NPC snapshot: "+p[0]);
            rows.Add(new(p[0],p[1],zone,entity,index,p[5],pos,p[9],p[10]));
        }
        return rows.ToArray();
    }
    internal static int ImportSnapshots(string source,string destination)
    {
        var incoming=ReadSnapshots(source);var existing=File.Exists(destination)?ReadSnapshots(destination):[];
        var ids=existing.Select(x=>x.SnapshotId).ToHashSet(StringComparer.Ordinal);
        if(incoming.Any(x=>ids.Contains(x.SnapshotId)))throw new InvalidDataException("Snapshot ID already exists in Manager.");
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using(var w=new StreamWriter(temp))
            {
                w.WriteLine("PNOBS1");
                foreach(var n in existing.Concat(incoming))w.WriteLine(string.Join("\t",n.SnapshotId,n.CapturedUtc,n.Zone,n.EntityId,n.EntityIndex,n.Name,n.Position.X.ToString("R",CultureInfo.InvariantCulture),n.Position.Y.ToString("R",CultureInfo.InvariantCulture),n.Position.Z.ToString("R",CultureInfo.InvariantCulture),n.Source,n.EvidenceRef));
            }
            _=ReadSnapshots(temp);File.Move(temp,destination,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
        return incoming.Length;
    }
}
