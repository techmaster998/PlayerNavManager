using PlayerNavManager.Navigation;
using System.Numerics;

var demo=Source.Demo();
Console.WriteLine(Diagnostics.Run(demo));
var wide=Baker.Resolution(1200,1200,20,.3f);
var tall=Baker.Resolution(500,300,580,.3f);
if(wide.Cell!=.4f || tall.Vertical!=.15f || tall.Cell!=.3f)
    throw new Exception("Unexpected grid resolution.");
var stray=Baker.Build(demo with { Vertices=[..demo.Vertices,9000,5000,9000] },new());
if(stray.BakeResolution!=(.3f,.1f)) throw new Exception("Unused vertex affected bounds.");
var m=Baker.Build(demo,new());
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
foreach(string file in args) Console.WriteLine(Diagnostics.Run(Source.Load(file)));
Console.WriteLine("All checks passed.");
