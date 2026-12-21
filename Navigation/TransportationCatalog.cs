using System.Globalization;
using System.Numerics;
namespace PlayerNavManager.Navigation;

// Stable registry IDs are independent of localized names and zone-line IDs.
internal sealed record TransportationLocation(string Id,string Kind,int Index,int Bit,int Zone,int Number,int Npc,int Expansion,int Group,int Gil,Vector3 Candidate,string Source,string Name);
internal static class TransportationCatalog
{
    internal static TransportationLocation[] Read(string file)
    {
        using var reader=File.OpenText(file);
        if(reader.BaseStream.Length>1024*1024 || reader.ReadLine()!="PNLOC1") throw new InvalidDataException("Invalid transportation catalog.");
        var result=new List<TransportationLocation>();var ids=new HashSet<string>();var bits=new HashSet<(string,int)>();
        while(reader.ReadLine() is string line)
        {
            var p=line.Split('\t');
            if(p.Length!=15 || result.Count>=2048) throw new InvalidDataException("Invalid transportation location.");
            int I(int n)=>int.Parse(p[n],CultureInfo.InvariantCulture);
            float F(int n)=>float.Parse(p[n],CultureInfo.InvariantCulture);
            var a=new TransportationLocation(p[0],p[1],I(2),I(3),I(4),I(5),I(6),I(7),I(8),I(9),new(F(10),F(11),F(12)),p[13],p[14]);
            if(a.Kind is not ("hp" or "sg") || a.Id!=$"{a.Kind}:{a.Index}" ||
                a.Index<0 || a.Index>127 || a.Zone<1 || a.Zone>999 || a.Number<1 || a.Number>9 ||
                (a.Kind=="hp" ? a.Bit!=32+a.Index : a.Bit<96||a.Bit>=224) ||
                a.Npc< -1 || a.Npc>4095 || a.Expansion< -1 || a.Expansion>31 || a.Group<0 || a.Group>99 ||
                a.Gil is not (500 or 1000) || !Finite(a.Candidate) || a.Name.Length is <1 or >128 ||
                a.Source is not ("superwarp" or "lsb-candidate" or "topaz-candidate") ||
                !ids.Add(a.Id) || !bits.Add((a.Kind,a.Bit))) throw new InvalidDataException("Invalid or duplicate location "+a.Id);
            result.Add(a);
        }
        if(result.Count==0) throw new InvalidDataException("Empty transportation catalog.");
        return result.ToArray();
    }
    internal static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z)&&Math.Abs(v.X)<100000&&Math.Abs(v.Y)<100000&&Math.Abs(v.Z)<100000;
}
