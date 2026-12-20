using PlayerNavManager.Navigation;
using System.Numerics;

internal static class WorldAuditChecks
{
    internal static void Run()
    {
        string root=Path.Combine(Path.GetTempPath(),"PNAV-audit-"+Guid.NewGuid().ToString("N"));
        try
        {
            string modules=Path.Combine(root,"modules");
            string data=Path.Combine(root,"data");
            Directory.CreateDirectory(modules);
            Directory.CreateDirectory(data);
            string baseFile=Path.Combine(modules,"zone_lines.lua");
            File.WriteAllText(baseFile,"return {\n{1,2,1,1,0,3,1,1,1},\n{2,1,1,1,0,3,1,1,1},\n}\n");
            var mesh=new Surface([new(0,0,0),new(40,0,0),new(0,40,0),..Enumerable.Repeat(new Vector3(0,0,0),128)],
                [new([0,1,2],[-1,-1,-1])]);
            for(int z=1;z<=3;z++)
            {
                using var stream=File.Create(Path.Combine(data,z+".pnav"));
                Cache.Write(stream,mesh);
            }
            string report=Path.Combine(root,"audit.tsv");
            var progress=new Progress<string>(_=>{});
            string index=Path.Combine(data,"world-index.tsv");
            WorldAudit.Run(root,data,report,progress);
            var original=File.ReadAllLines(index);
            string baseHash=original.Single(s=>s.StartsWith("catalog\t"));
            if(original.Any(s=>s.StartsWith("extended\t")) || !original.Contains("2\tc1\tc2"))
                throw new Exception("Base world index not preserved.");

            // The 16-yalm catalog crossing uses the same exact-floor and
            // trajectory checks as shorter crossings; no baking required.
            string extra=Path.Combine(modules,"zone_lines_extended.lua");
            File.WriteAllText(extra,"return {\n{2,3,2,2,0,18,2,2,2},\n{3,2,2,2,0,4,2,2,2},\n}\n");
            WorldAudit.Run(root,data,report,progress);
            var updated=File.ReadAllLines(index);
            long hash=0;
            foreach(byte b in File.ReadAllBytes(extra)) hash=(hash*31+b)%2147483647;
            if(!updated.Contains(baseHash) || !updated.Contains($"extended\t{hash}") ||
               !updated.Contains("2\tc1\tc2") || !updated.Contains("2\tc1\tc3") ||
               !updated.Contains("2\tc4\tc2") || !updated.Contains("3\tc3\tc4"))
                throw new Exception("Supplemental catalog IDs or connectivity incorrect.");
            // Envelope conversion must not change the generated world index.
            foreach(string file in Directory.EnumerateFiles(data,"*.pnav"))
            {
                var raw=File.ReadAllBytes(file);
                var optimized=PNavCodec.Encode(raw,CompressionProfile.Compact);
                if(!PNavCodec.IsEnvelope(optimized)) throw new Exception("Expected compressed audit fixture.");
                File.WriteAllBytes(file,optimized);
            }
            WorldAudit.Run(root,data,report,progress);
            if(!File.ReadAllLines(index).SequenceEqual(updated))
                throw new Exception("Compression changed world connectivity or fingerprints.");
            Console.WriteLine("Base, supplemental and compressed world-index checks passed.");
        }
        finally
        {
            if(Directory.Exists(root)) Directory.Delete(root,true);
        }
    }
}
