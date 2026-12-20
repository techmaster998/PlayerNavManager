using System.Diagnostics;
namespace PlayerNavManager.Navigation;

internal enum CompressionOperation { Analyze, Benchmark, Compress, Decompress, Verify }
internal sealed record CompressionResult(string File,long Source,long Raw,long Fast,long Compact,long Output,
    double FastMs,double CompactMs,double FastDecodeMs,double CompactDecodeMs,string Status);

internal static class CompressionBatch
{
    internal static string Reports => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PlayerNavManager","diagnostics","compression");
    private static string Canonical(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static bool Within(string path,string root) =>
        path.Equals(root,StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    internal static void ValidateFolders(string input,string output)
    {
        if(!Directory.Exists(input)) throw new DirectoryNotFoundException("Choose an existing source folder.");
        if(string.IsNullOrWhiteSpace(output)) throw new ArgumentException("Choose a separate destination folder.");
        input=Canonical(input);output=Canonical(output);
        if(Within(input,output)||Within(output,input)) throw new ArgumentException("Source and destination must be separate, non-nested folders.");
    }
    private static bool Metadata(string file)
    {
        string n=Path.GetFileName(file);
        return n.EndsWith(".pnav.maps",StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(".points.tsv",StringComparison.OrdinalIgnoreCase)
            || n.Equals("world-index.tsv",StringComparison.OrdinalIgnoreCase);
    }
    private static void Equal(byte[] a,byte[] b)
    {
        if(!a.AsSpan().SequenceEqual(b)) throw new InvalidDataException("Byte comparison failed; existing file differs.");
    }
    // A temporary sibling is verified before publication. Existing destinations
    // are never replaced; a resumed job must actually match the source.
    private static string Publish(string target,byte[] bytes,Action<string> validate)
    {
        if(File.Exists(target)) { validate(target);return "Already verified"; }
        string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { f.Write(bytes);f.Flush(true); }
            validate(temp);File.Move(temp,target,false);return "Verified and saved";
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    internal static CompressionResult[] Run(string input,string output,CompressionOperation operation,CompressionProfile profile,
        IProgress<CompressionResult>? progress,CancellationToken cancel,string? reportFolder=null)
    {
        if(!Directory.Exists(input)) throw new DirectoryNotFoundException("Choose an existing source folder.");
        bool convert=operation is CompressionOperation.Compress or CompressionOperation.Decompress;
        bool compare=operation==CompressionOperation.Verify && !string.IsNullOrWhiteSpace(output);
        if(convert||compare) ValidateFolders(input,output);
        if(compare&&!Directory.Exists(output)) throw new DirectoryNotFoundException("Destination does not exist.");
        var all=Directory.EnumerateFiles(input).OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToArray();
        var files=all.Where(f=>Path.GetExtension(f).Equals(".pnav",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(files.Length==0) throw new InvalidDataException("No .pnav files found in source.");
        if(convert) Directory.CreateDirectory(output);
        reportFolder??=Reports;
        Directory.CreateDirectory(reportFolder);
        string report=Path.Combine(reportFolder,$"compression-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.tsv");
        using var writer=new StreamWriter(report);
        writer.AutoFlush=true;
        writer.WriteLine("file\tsource_bytes\traw_bytes\tfast_bytes\tcompact_bytes\toutput_bytes\tfast_encode_ms\tcompact_encode_ms\tfast_decode_ms\tcompact_decode_ms\tstatus");
        var results=new List<CompressionResult>();
        void Record(CompressionResult r)
        {
            results.Add(r);progress?.Report(r);
            string Clean(string s)=>s.Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
            writer.WriteLine(FormattableString.Invariant($"{Clean(r.File)}\t{r.Source}\t{r.Raw}\t{r.Fast}\t{r.Compact}\t{r.Output}\t{r.FastMs:F1}\t{r.CompactMs:F1}\t{r.FastDecodeMs:F1}\t{r.CompactDecodeMs:F1}\t{Clean(r.Status)}"));
        }
        foreach(string file in files)
        {
            cancel.ThrowIfCancellationRequested();
            string name=Path.GetFileName(file);
            long source=0,rawSize=0,fast=-1,compact=-1,outputSize=-1;
            double fastMs=-1,compactMs=-1,fastDec=-1,compactDec=-1;
            string status;
            try
            {
                source=new FileInfo(file).Length;
                byte[] raw=PNavCodec.Read(file);rawSize=raw.Length;
                // Validate actual geometry as well as the envelope checksum.
                using(var stream=new MemoryStream(raw,false)) Cache.Read(stream);
                if(operation==CompressionOperation.Benchmark)
                {
                    foreach(var mode in Enum.GetValues<CompressionProfile>())
                    {
                        var timer=Stopwatch.StartNew();byte[] encoded=PNavCodec.Encode(raw,mode,cancel);
                        double encodeMs=timer.Elapsed.TotalMilliseconds;timer.Restart();
                        using var stream=new MemoryStream(encoded,false);
                        Equal(raw,PNavCodec.Decode(stream));
                        double decodeMs=timer.Elapsed.TotalMilliseconds;
                        if(mode==CompressionProfile.Fast) {fast=encoded.Length;fastMs=encodeMs;fastDec=decodeMs;}
                        else {compact=encoded.Length;compactMs=encodeMs;compactDec=decodeMs;}
                    }
                    status="Both profiles verified";
                }
                else if(convert)
                {
                    string target=Path.Combine(output,name);
                    if(File.Exists(target))
                    {
                        Equal(raw,PNavCodec.Read(target));
                        bool correct=operation==CompressionOperation.Decompress?PNavCodec.IsRawFile(target)
                            :PNavCodec.HasProfile(target,profile) ||
                             (PNavCodec.IsRawFile(target) && PNavCodec.Encode(raw,profile,cancel).AsSpan().SequenceEqual(raw));
                        if(!correct) throw new InvalidDataException("Existing file uses a different profile; choose a new destination.");
                        status="Already verified";
                    }
                    else
                    {
                        byte[] bytes=operation==CompressionOperation.Compress?PNavCodec.Encode(raw,profile,cancel):raw;
                        cancel.ThrowIfCancellationRequested();
                        status=Publish(target,bytes,p=>{
                            Equal(raw,PNavCodec.Read(p));
                            Equal(bytes,File.ReadAllBytes(p));
                        });
                    }
                    outputSize=new FileInfo(target).Length;
                }
                else if(compare)
                {
                    string target=Path.Combine(output,name);
                    Equal(raw,PNavCodec.Read(target));outputSize=new FileInfo(target).Length;
                    status="Exact raw match";
                }
                else status="Valid PNAV";
            }
            catch(OperationCanceledException) { throw; }
            catch(Exception ex) { status="ERROR: "+ex.Message; }
            Record(new(name,source,rawSize,fast,compact,outputSize,fastMs,compactMs,fastDec,compactDec,status));
        }
        if(convert||compare)
        {
            foreach(string file in all.Where(Metadata))
            {
                cancel.ThrowIfCancellationRequested();
                string name=Path.GetFileName(file),target=Path.Combine(output,name);
                long size=0,outSize=-1;string status;
                try
                {
                    byte[] data=File.ReadAllBytes(file);size=data.Length;
                    if(convert) status=Publish(target,data,p=>Equal(data,File.ReadAllBytes(p)));
                    else {Equal(data,File.ReadAllBytes(target));status="Exact metadata match";}
                    outSize=new FileInfo(target).Length;
                }
                catch(Exception ex) { status="ERROR: "+ex.Message; }
                Record(new(name,size,size,-1,-1,outSize,-1,-1,-1,-1,status));
            }
        }
        if(convert||compare)
        {
            var expected=all.Where(f=>Path.GetExtension(f).Equals(".pnav",StringComparison.OrdinalIgnoreCase)||Metadata(f))
                .Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var extra in Directory.EnumerateFiles(output).Where(f=>Path.GetExtension(f).Equals(".pnav",StringComparison.OrdinalIgnoreCase)||Metadata(f)))
            {
                cancel.ThrowIfCancellationRequested();
                string name=Path.GetFileName(extra);
                if(!expected.Contains(name))
                    Record(new(name,0,0,-1,-1,new FileInfo(extra).Length,-1,-1,-1,-1,"ERROR: Extra destination file; left untouched."));
            }
        }
        return results.ToArray();
    }
}
