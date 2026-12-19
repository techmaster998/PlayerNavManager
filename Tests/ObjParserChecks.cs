using System.Globalization;
using System.Diagnostics;
using PlayerNavManager.Navigation;

internal static class ObjParserChecks
{
    internal static Source Legacy(string path)
    {
        var vertices = new List<float>();
        var faces = new List<int>();
        int lineNo = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNo++;
            var t = line.AsSpan().TrimStart();
            if (t.Length < 2 || !char.IsWhiteSpace(t[1]) || t[0] is not ('v' or 'f')) continue;
            var fields = line.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 4) throw new InvalidDataException($"Incomplete OBJ record at line {lineNo}.");
            if (fields[0] == "v")
            {
                for (int j = 1; j <= 3; ++j)
                {
                    float v = float.Parse(fields[j], CultureInfo.InvariantCulture);
                    if (!float.IsFinite(v) || Math.Abs(v)>100000) throw new InvalidDataException($"Bad vertex at {lineNo}.");
                    vertices.Add(v);
                }
            }
            else
            {
                int Index(string token)
                {
                    int i = int.Parse(token.Split('/')[0], CultureInfo.InvariantCulture);
                    i = i < 0 ? vertices.Count / 3 + i : i - 1;
                    if ((uint)i >= vertices.Count / 3) throw new InvalidDataException($"Bad face at {lineNo}.");
                    return i;
                }
                int first = Index(fields[1]), prev = Index(fields[2]);
                for (int j = 3; j < fields.Length; j++)
                {
                    int next = Index(fields[j]);
                    faces.Add(first); faces.Add(prev); faces.Add(next); prev = next;
                }
            }
        }
        if (faces.Count == 0) throw new InvalidDataException("No OBJ faces found.");
        return new(Path.GetFileName(path), vertices.ToArray(), faces.ToArray());
    }


    internal static void Run()
    {
        string path=Path.GetTempFileName();
        try
        {
            File.WriteAllText(path,"# test\n  v 0 0 -0\n\tv 1e0 0 0 1\nv 1 1 0 # comment\nv 0 1 0\nvt 0 0\nvn 0 0 1\nf 1/2/3 2//3 3 4 # quad\nf -4 -3 -2\nf +1\t2\u20033\n");
            Compare(path);
            foreach(string bad in new[]{"v 0 0\n","v NaN 0 0\n","v 0 0 100001\n","v 0 0 0\nf 1 1 0\n","v 0 0 0\nf 1 1 -2\n","v 0 0 0\nf 1 1\n","v 0 0 0\nf /1 1 1\n","v 0 0 0\n"})
            {
                File.WriteAllText(path,bad);
                Type? Failure(Func<Source> load) { try { load(); return null; } catch(Exception ex) { return ex.GetType(); } }
                var old=Failure(()=>Legacy(path));
                if(old==null || old!=Failure(()=>Source.Load(path))) throw new Exception("OBJ rejection mismatch.");
            }
        }
        finally { File.Delete(path); }
    }
    internal static void Compare(string path)
    {
        var old=Legacy(path);
        var current=Source.Load(path);
        if(!old.Faces.SequenceEqual(current.Faces) || !old.Vertices.Select(BitConverter.SingleToInt32Bits).SequenceEqual(current.Vertices.Select(BitConverter.SingleToInt32Bits)))
            throw new Exception("OBJ geometry mismatch.");
    }
    internal static void Benchmark(string path)
    {
        Compare(path);
        for(int i=0;i<3;i++)
        {
            void Measure(string name,Func<Source> load)
            {
                long before=GC.GetAllocatedBytesForCurrentThread();
                var sw=Stopwatch.StartNew();
                var source=load();
                sw.Stop();
                Console.WriteLine($"{name}: {sw.Elapsed.TotalMilliseconds:F1} ms; {GC.GetAllocatedBytesForCurrentThread()-before:N0} allocated bytes; {source.Faces.Length/3:N0} triangles");
            }
            if(i%2==0) { Measure("Legacy",()=>Legacy(path)); Measure("Span",()=>Source.Load(path)); }
            else { Measure("Span",()=>Source.Load(path)); Measure("Legacy",()=>Legacy(path)); }
        }
    }
}
