using PlayerNavManager.Navigation;
using System.Numerics;

GeometryProfileChecks.Run();
WorldAuditChecks.Run();
TransportationChecks.Run();
TransportationProviderChecks.Run();
CompressionChecks.Run();
GameMapChecks.Run();
ObjParserChecks.Run();
DirectRecastChecks.Run();
if(args is ["--provider",var providerPath]) { DirectRecastChecks.Compare(Source.Load(providerPath),new(Detail:true)); return; }
if(args is ["--obj",var parserPath]) { ObjParserChecks.Benchmark(parserPath); return; }

if(args is ["--detail",var sourcePath,var outputPath])
{
    var source=Source.Load(sourcePath);
    var coarse=Baker.Build(source,new());
    var detailed=Baker.Build(source,new(Detail:true));
    var point=new Vector3(283.76f,-95.39f,8.76f);
    Console.WriteLine($"Coarse floor: {Elevation.Nearest(coarse,point)}; detailed floor: {Elevation.Nearest(detailed,point)}");
    using var output=new FileStream(outputPath,FileMode.CreateNew,FileAccess.ReadWrite);
    Cache.Write(output,detailed);output.Position=0;Cache.Read(output);
    Console.WriteLine($"PNAV v2: {output.Length:N0} bytes");
    return;
}
var detailDemo=Baker.Build(Source.Demo(),new(Detail:true));
using(var detailBytes=new MemoryStream())
{
    Cache.Write(detailBytes,detailDemo);detailBytes.Position=0;
    var copy=Cache.Read(detailBytes);
    if(copy.Detail==null || copy.Detail.Length!=copy.Polygons.Length ||
       !copy.Detail.SelectMany(d=>d.Vertices).SequenceEqual(detailDemo.Detail!.SelectMany(d=>d.Vertices)))
        throw new Exception("Detail round trip failed.");
}
FolderChecks.Run();
TimingChecks.Run();
PreviewChecks.Run(null);
if(args is ["--preview",var objPath]) { PreviewChecks.Run(objPath);return; }
BatchChecks.Run(args);
var levels=new Surface([new(0,0,0),new(10,0,0),new(0,10,0),
    new(0,0,6),new(10,0,6),new(0,10,6)],
    [new([0,1,2],[-1,-1,-1]),new([3,4,5],[-1,-1,-1]),new([0,4,2],[-1,-1,-1])]);
if(!Elevation.Peaks(levels).SequenceEqual(new float[]{0,6}) ||
   Math.Abs(Elevation.At(levels,2,5,2)-3)>.001f || Elevation.At(levels,1,5,2)!=6)
    throw new Exception("Elevation detection failed.");
if(Elevation.Locate(levels,new(1,1,6)).Id!=1 ||
   Elevation.Locate(levels,new(20,20,0)).Id!=-1 ||
   Elevation.Locate(levels,new(1,1,3)).Id!=-1)
    throw new Exception("Floor selection failed.");
var demo=Source.Demo();
Console.WriteLine(Diagnostics.Run(demo));
var wide=Baker.Resolution(1200,1200,20,.3f);
var tall=Baker.Resolution(500,300,580,.3f);
if(wide.Cell!=.4f || tall.Vertical!=.15f || tall.Cell!=.3f)
    throw new Exception("Unexpected grid resolution.");
var stray=Baker.Build(demo with { Vertices=[..demo.Vertices,9000,5000,9000] },new());
if(stray.BakeResolution!=(.3f,.1f)) throw new Exception("Unused vertex affected bounds.");
var m=Baker.Build(demo,new());
ViewChecks.Run(m,args);
int Nearest(float x)=>Enumerable.Range(0,m.Centers.Length)
    .MinBy(i=>Vector3.DistanceSquared(m.Centers[i],new Vector3(x,0,0)));
int left=Nearest(-16),right=Nearest(16),island=Nearest(0);
var route=Routes.Find(m,left,right,m.Centers[left],m.Centers[right]);
if(route.Count<3 || !route.Any(v=>Math.Abs(v.Y)>5)) throw new Exception("Expected a route around the gap.");
if(Routes.Find(m,left,island,m.Centers[left],m.Centers[island]).Count!=0) throw new Exception("Island reachable.");
using var bytes=new MemoryStream();
Cache.Write(bytes,m);
bytes.SetLength(bytes.Length-1);
bytes.Position=0;
try { Cache.Read(bytes); throw new Exception("Accepted a truncated file."); }
catch(EndOfStreamException) {}
if(args is ["--road",var path])
{
    using var stream=new MemoryStream();
    if(Path.GetExtension(path).Equals(".obj",StringComparison.OrdinalIgnoreCase))
    {
        var raw=Source.Load(path);
        var baked=Baker.Build(raw,new());
        if(baked.Input?.Faces.Length!=131573*3 || raw.Faces.Length!=1859263*3)
            throw new Exception("Unexpected terrain layer selection.");
        Cache.Write(stream,baked);
    }
    else
    {
        using var input=File.OpenRead(path);
        input.CopyTo(stream);
    }
    stream.Position=0;
    var city=Cache.Read(stream);
    Vector3 a=new(60.734f,25.63f,0), b=new(101.02f,-7.41f,-.2f);
    var from=Elevation.Locate(city,a);
    var to=Elevation.Locate(city,b);
    Console.WriteLine($"Road floors {from} to {to}");
    if(from.Id<0 || to.Id<0 || Math.Abs(from.Z-a.Z)>.5f || Math.Abs(to.Z-b.Z)>.5f ||
       Routes.Find(city,from.Id,to.Id,a,b).Count<2)
        throw new Exception("Northern San d'Oria road disconnected or missing.");
}
else if(args is not ["--batch" or "--maps",_,_]) foreach(string file in args) Console.WriteLine(Diagnostics.Run(Source.Load(file)));
Console.WriteLine("All checks passed.");
