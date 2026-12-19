using PlayerNavManager.Navigation;
using System.Diagnostics;
internal static class PreviewChecks
{
    internal static void Run(string? zone)
    {
        string dir=Directory.CreateTempSubdirectory().FullName;
        try
        {
            string path=zone??Path.Combine(dir,"floor.obj");
            if(zone==null) File.WriteAllText(path,"v 0 0 0\nv 0 0 30\nv 30 0 30\nv 30 0 0\nf 1 2 3 4\n");
            var timer=Stopwatch.StartNew();
            var first=PreviewCache.Open(path,new(),false,dir);
            var cold=timer.Elapsed.TotalSeconds;
            timer.Restart();
            var next=PreviewCache.Open(path,new(),false,dir);
            var warm=timer.Elapsed.TotalSeconds;
            string entry=Directory.GetFiles(dir,"*.preview").Single();
            Console.WriteLine($"Cold {cold:F3}s, cached {warm:F3}s, {new FileInfo(entry).Length:N0} bytes, {next.Output.Polygons.Length} polygons.");
            using var a=new MemoryStream();using var b=new MemoryStream();
            Cache.Write(a,first.Output);Cache.Write(b,next.Output);
            if(next.Note!="Loaded from cache" || !a.ToArray().SequenceEqual(b.ToArray()) ||
               !first.Output.Input!.Faces.SequenceEqual(next.Output.Input!.Faces) ||
               !first.Input.Vertices.SequenceEqual(next.Input.Vertices) ||
               first.Output.BakeResolution!=next.Output.BakeResolution)
                throw new Exception("Cache round trip failed.");
            if(zone!=null) return;
            File.WriteAllText(entry,"broken");
            if(PreviewCache.Open(path,new(),false,dir).Note!="Baked and cached" ||
               PreviewCache.Open(path,new(),true,dir).Note!="Baked and cached" ||
               PreviewCache.Open(path,new(Radius:1),false,dir).Note!="Baked and cached")
                throw new Exception("Rebuild failed.");
            var time=File.GetLastWriteTimeUtc(path);
            File.WriteAllText(path,File.ReadAllText(path).Replace("30","31"));
            File.SetLastWriteTimeUtc(path,time);
            if(PreviewCache.Open(path,new(),false,dir).Note!="Baked and cached") throw new Exception("Stale OBJ.");
        }
        finally { Directory.Delete(dir,true); }
    }
}
