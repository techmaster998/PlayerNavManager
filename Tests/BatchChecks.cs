using PlayerNavManager.Navigation;

internal static class BatchChecks
{
    internal static void Run(string[] args)
    {
        var root=Directory.CreateTempSubdirectory("manager-queue-");
        try
        {
            var input=root.CreateSubdirectory("source").FullName;
            var output=root.CreateSubdirectory("output").FullName;
            void Add(string file,string text="bad") => File.WriteAllText(Path.Combine(input,file),text);
            if(Batch.Suggest("231.pnav")!="Northern San d'Oria - 231.pnav" || Batch.Suggest("King Ranperre's Tomb.obj")!="King Ranperre's Tomb - 190.pnav" || Batch.Match("Northern San d’Oria")!=231 || Batch.Match("King Ranperre's Tomb")!=190 ||
                Batch.Match("Southern_San_dOria_[S]")!=80 || Batch.Match("Southern San d'Oria")!=230 ||
                Batch.Match("0231")!=231 || Batch.Match("Northern San d'Oria (1)")!=0)
                throw new Exception("Zone lookup failed.");
            Add("001.obj"); Add("unknown.obj"); Add("230.obj"); Add("Southern San d'Oria.obj");
            Add("232.obj"); Add("not input.txt");
            var existing=Path.Combine(output,"232.pnav");
            File.WriteAllText(existing,"keep");
            Add("233.OBJ","v 0 0 0\nv 0 0 20\nv 20 0 20\nv 20 0 0\nf 1 2 3 4");
            var items=Batch.Scan(input,output);
            if(items.Length!=6 || items.Count(i=>i.Status=="Duplicate zone")!=2 ||
               items.Count(i=>i.Status=="Unknown name")!=1 || items.Count(i=>i.Status=="Numeric file exists")!=1)
                throw new Exception("Scan failed.");
            var jobs=items.Where(i=>i.Status=="Ready").ToArray();
            try { Batch.Bake(jobs[0],new()); throw new Exception("Accepted malformed input."); }
            catch(InvalidDataException) {}
            Batch.Bake(jobs[1],new());
            if(Batch.Bake(jobs[1],new())!="Already exists" || File.ReadAllText(existing)!="keep" ||
                File.Exists(Path.Combine(output,"1.pnav")) || Directory.GetFiles(output).Length!=2)
                throw new Exception("Unexpected overwrite or partial export.");
            if(args is ["--batch",var city,var tomb])
            {
                File.Delete(Path.Combine(input,"001.obj"));
                foreach(var file in new[]{city,tomb}) File.Copy(file,Path.Combine(input,Path.GetFileName(file)));
                var real=Batch.Scan(input,output).Where(i=>i.Status=="Ready").ToArray();
                if(real.Length!=2) throw new Exception("Expected two named zones.");
                foreach(var item in real)
                {
                    Console.WriteLine($"{item.Output} {Batch.Bake(item,new())}");
                    using var stream=File.OpenRead(item.Output!);
                    int count=Cache.Read(stream).Polygons.Length;
                    if(count!=(Path.GetFileName(item.Output)=="Northern San d'Oria - 231.pnav"?2180:4467))
                        throw new Exception("Unexpected zone geometry.");
                }
                if(Batch.Scan(input,output).Any(i=>i.Status=="Ready")) throw new Exception("Resume failed.");
            }
        }
        finally { root.Delete(true); }
        Console.WriteLine("Batch checks passed.");
    }
}
