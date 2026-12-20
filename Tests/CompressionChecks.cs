using PlayerNavManager.Navigation;
internal static class CompressionChecks
{
    private static void Assert(bool ok,string name)
    {
        if(!ok) throw new Exception("Compression: "+name);
    }
    private static byte[] Hex(string s)=>Convert.FromHexString(s);
    internal static void Run()
    {
        byte[] raw=Hex("504e415602000300010000000000000000000000000000000041000000000000000000000000000000410000000003000001000200ffffffffffff04000300000000000000000000000000000000410000000000000000000000000000004100000000000000400000004000000040000103010203020003");
        byte[] fast=Hex("504e433178000000780000003400008016094f5fab504e415602000300010001001f411000018103000001000200ff01003f04000335001100010015400400800103010203020003");
        byte[] compact=Hex("504e433178000000780000002900000016094f5f0bf0730c63626066606440038ed8f8cc0c40854c0cffc18005c42542131038c0312333231333d04200");
        foreach(var bytes in new[]{raw,fast,compact})
        {
            using var s=new MemoryStream(bytes,false);
            Assert(PNavCodec.Decode(s).SequenceEqual(raw),"independent codec vector");
            s.Position=0;Assert(Cache.Read(s).Detail?.Length==1,"read compressed geometry");
        }
        var large=new byte[160_000];new Random(42).NextBytes(large);
        "PNAV"u8.CopyTo(large);Array.Fill(large,(byte)6,65536,65536);
        foreach(var profile in Enum.GetValues<CompressionProfile>())
        {
            foreach(var payload in new[]{raw,large})
            {
                var encoded=PNavCodec.Encode(payload,profile);
                Assert(encoded.Length<=payload.Length,"never expand");
                Assert(PNavCodec.Decode(new MemoryStream(encoded)).SequenceEqual(payload),"round trip "+profile);
                if(PNavCodec.IsEnvelope(encoded))
                {
                    var corrupt=(byte[])encoded.Clone();corrupt[16]^=1;
                    Reject(corrupt);Reject(encoded[..^1]);Reject([..encoded,0]);
                }
            }
        }
        string root=Path.Combine(Path.GetTempPath(),"pnav-compression-"+Guid.NewGuid().ToString("N"));
        string src=Path.Combine(root,"source"),dst=Path.Combine(root,"fast"),restored=Path.Combine(root,"restored"),reports=Path.Combine(root,"reports");
        Directory.CreateDirectory(src);
        try
        {
            File.WriteAllBytes(Path.Combine(src,"231.pnav"),raw);
            File.WriteAllText(Path.Combine(src,"231.pnav.maps"),"sidecar");
            File.WriteAllText(Path.Combine(src,"world-index.tsv"),"PNWORLD2\n");
            File.WriteAllText(Path.Combine(src,"journey-1.tsv"),"private diagnostic");
            CompressionResult[] Run(string from,string to,CompressionOperation op)=>CompressionBatch.Run(from,to,op,CompressionProfile.Fast,null,default,reports);
            var first=Run(src,dst,CompressionOperation.Compress);
            Assert(first.Length==3 && first.All(r=>r.Status=="Verified and saved"),"separate batch");
            Assert(!File.Exists(Path.Combine(dst,"journey-1.tsv")),"exclude diagnostics");
            Assert(Run(src,dst,CompressionOperation.Compress).All(r=>r.Status=="Already verified"),"resume");
            Assert(Run(src,dst,CompressionOperation.Verify).All(r=>!r.Status.StartsWith("ERROR")),"verify");
            Assert(Run(dst,restored,CompressionOperation.Decompress).All(r=>r.Status=="Verified and saved"),"decompress");
            Assert(File.ReadAllBytes(Path.Combine(restored,"231.pnav")).SequenceEqual(raw),"restored bytes");
            Assert(File.ReadAllBytes(Path.Combine(src,"231.pnav")).SequenceEqual(raw),"preserve source");
            File.WriteAllText(Path.Combine(dst,"world-index.tsv"),"changed");
            Assert(Run(src,dst,CompressionOperation.Compress).Any(r=>r.Status.StartsWith("ERROR")),"conflict detected");
            Assert(File.ReadAllText(Path.Combine(dst,"world-index.tsv"))=="changed","conflict not overwritten");
            try {CompressionBatch.ValidateFolders(src,Path.Combine(src,"nested"));throw new Exception("Accepted nested output");}
            catch(ArgumentException){}
        }
        finally {Directory.Delete(root,true);}
        Console.WriteLine("PNC1 round trip, geometry, corruption, batch metadata, resume and verification passed.");
    }
    private static void Reject(byte[] input)
    {
        bool rejected=false;
        try {PNavCodec.Decode(new MemoryStream(input));}
        catch(InvalidDataException){rejected=true;}
        catch(EndOfStreamException){rejected=true;}
        Assert(rejected,"reject corrupt envelope");
    }
}
