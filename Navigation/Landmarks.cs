using System.Globalization;
using System.Numerics;
namespace PlayerNavManager.Navigation;

internal sealed record Landmark(string Kind,string Name,Vector3 Position)
{
    internal static Landmark[] Read(string file,int zone)
    {
        using var input=File.OpenText(file);
        if(input.BaseStream.Length>1024*1024 || input.ReadLine()!="PNS1\t"+zone)
            throw new InvalidDataException("Wrong snapshot zone or format.");
        var result=new List<Landmark>();
        while(input.ReadLine() is string line)
        {
            var p=line.Split('\t');
            if(p.Length!=5 || p[0] is not ("player" or "mark" or "npc") || p[1].Length>128)
                throw new InvalidDataException("Invalid point.");
            float Coord(int i)
            {
                float a=float.Parse(p[i],CultureInfo.InvariantCulture);
                if(!float.IsFinite(a)||Math.Abs(a)>100000) throw new InvalidDataException("Invalid location.");
                return a;
            }
            result.Add(new(p[0],p[1],new(Coord(2),Coord(3),Coord(4))));
        }
        if(result.Count==0 || result[0].Kind!="player") throw new InvalidDataException("Missing player.");
        return result.ToArray();
    }
    public override string ToString()=>Name;
}
