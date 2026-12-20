using System.Buffers.Binary;
using System.IO.Compression;
using PlayerNavManager.Navigation;

internal static class GameMapChecks
{
    private const int Side=256;
    private static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception("Game map: "+label);
    }
    private static byte[] Header(uint type,int depth,int length)
    {
        var data=new byte[0x41+44+length];
        var h=data.AsSpan(0x41,44);
        BinaryPrimitives.WriteUInt32LittleEndian(h,40);
        BinaryPrimitives.WriteInt32LittleEndian(h[4..],Side);BinaryPrimitives.WriteInt32LittleEndian(h[8..],Side);
        BinaryPrimitives.WriteUInt16LittleEndian(h[12..],1);BinaryPrimitives.WriteUInt16LittleEndian(h[14..],(ushort)depth);
        BinaryPrimitives.WriteUInt32LittleEndian(h[40..],type);
        return data;
    }
    private static byte[] Bitmap8()
    {
        var data=Header(10,8,1024+Side*Side);
        int start=0x41+44;
        // 0 red, 1 blue in stored BGRA palette.
        data[start+2]=255;data[start+4]=255;
        // First stored row (display bottom) blue; all others red.
        Array.Fill(data,(byte)1,start+1024,Side);
        return data;
    }
    private static byte[] Blocks(bool bc1)
    {
        int bytes=bc1?8:16;
        byte[] data=Header(bc1?0x44585431u:0x44585433u,0,8+Side*Side/16*bytes);
        int start=0x41+44+8;
        for(int i=0;i<Side*Side/16;i++)
        {
            int p=start+i*bytes+bytes-8;
            // RGB565 red then green. Select red at texel 0, green at
            // texel 1, interpolated color at texel 2, 3. Alpha is ignored.
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(p),0xf800);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(p+2),0x07e0);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(p+4),0xe4);
        }
        return data;
    }
    private static byte[] DecodePng(byte[] png)
    {
        using var compressed=new MemoryStream();
        int p=8;
        while(p+12<=png.Length)
        {
            int n=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(p));
            if(png.AsSpan(p+4,4).SequenceEqual("IDAT"u8)) compressed.Write(png,p+8,n);
            p+=n+12;
        }
        compressed.Position=0;using var z=new ZLibStream(compressed,CompressionMode.Decompress);
        using var output=new MemoryStream();z.CopyTo(output);return output.ToArray();
    }
    internal static void Run()
    {
        var rows=GameMapImport.Catalog();
        Check(rows.Length==640&&rows.Select(r=>r.Zone).Distinct().Count()==231,"catalog size");
        Check(rows.Any(r=>r.Zone==231&&r.Map==0&&r.FileId==5477),"Northern San d'Oria ID");
        Check(GameMapImport.Select("230,231,232").Length==3,"pilot filter");
        Check(GameMapImport.Select("2").Length==3,"multiple floors");
        var fixture=new byte[20000];
        var entries=rows.Take(100).Concat(rows.Where(r=>r.Zone is 230 or 231 or 232)).ToArray();
        for(int i=0;i<entries.Length;i++)
        {
            var r=entries[i];var record=fixture.AsSpan(101+14*i,14);
            BinaryPrimitives.WriteUInt16LittleEndian(record,(ushort)r.Zone);
            record[2]=(byte)r.Map;
            int basis=r.FileId>=54295?54295:r.FileId>=53295?53295:5312;
            record[4]=(byte)(basis==54295?2:basis==53295?1:0);
            record[5]=unchecked((byte)-5);
            BinaryPrimitives.WriteUInt16LittleEndian(record[8..],(ushort)(r.FileId-basis));
            BinaryPrimitives.WriteInt16LittleEndian(record[10..],-256);
            BinaryPrimitives.WriteInt16LittleEndian(record[12..],-255);
        }
        var projections=GameMapProjection.Extract(fixture,rows,default);
        Check(projections.Length==entries.Length&&projections.Any(p=>p.Zone==231&&p.Map==0&&p.Scale==5&&p.X==-256&&p.Y==-255&&p.MapCount==1),"offline map records and signed offsets");
        Check(GameMapProjection.Extract(new byte[1000],rows,default).Length==0,"unrecognized client metadata");
        var bitmap=GameMapDat.Decode(new MemoryStream(Bitmap8()));
        Check(bitmap.Rgb.AsSpan(0,3).SequenceEqual(new byte[]{255,0,0}),"palette / top row");
        Check(bitmap.Rgb.AsSpan((Side-1)*Side*3,3).SequenceEqual(new byte[]{0,0,255}),"bottom-up palette");
        foreach(bool bc1 in new[]{true,false})
        {
            var d=Blocks(bc1);var image=GameMapDat.Decode(new MemoryStream(d));
            Check(image.Rgb.AsSpan(0,9).SequenceEqual(new byte[]{255,0,0,0,255,0,170,85,0}),"block-color decode");
            try{GameMapDat.Decode(new MemoryStream(d[..^1]));throw new Exception("Truncated DAT accepted");}
            catch(EndOfStreamException){}
        }
        using(var f=new MemoryStream())
        {
            GameMapDat.WritePng(f,bitmap,default);
            var scan=DecodePng(f.ToArray());
            Check(scan.Length==Side*(Side*3+1),"PNG scanline length");
            Check(scan.AsSpan(1,3).SequenceEqual(new byte[]{255,0,0}),"PNG RGB");
            Check(scan.AsSpan((Side-1)*(Side*3+1)+1,3).SequenceEqual(new byte[]{0,0,255}),"PNG orientation");
        }
        string root=Path.Combine(Path.GetTempPath(),"pnav-game-map-"+Guid.NewGuid().ToString("N"));
        string game=Path.Combine(root,"game"),addon=Path.Combine(root,"addon"),reports=Path.Combine(root,"reports");
        Directory.CreateDirectory(Path.Combine(game,"ROM","42"));
        Directory.CreateDirectory(Path.Combine(game,"ROM2","43"));
        Directory.CreateDirectory(addon);
        try
        {
            byte[] ft=new byte[11000],vt=new byte[5500];
            BinaryPrimitives.WriteUInt16LittleEndian(ft.AsSpan(5477*2),(ushort)(42*128+7));vt[5477]=1;
            BinaryPrimitives.WriteUInt16LittleEndian(ft.AsSpan(5478*2),(ushort)(43*128+8));vt[5478]=2;
            File.WriteAllBytes(Path.Combine(game,"FTABLE.DAT"),ft);File.WriteAllBytes(Path.Combine(game,"VTABLE.DAT"),vt);
            string a=Path.Combine(game,"ROM","42","7.DAT"),b=Path.Combine(game,"ROM2","43","8.DAT");
            var original=Bitmap8();File.WriteAllBytes(a,original);File.WriteAllBytes(b,Blocks(false));
            File.WriteAllText(Path.Combine(addon,"PlayerNav.lua"),"-- fixture");
            Check(new ClientFileTable(game).Resolve(5478)==b,"VTABLE ROM selection");
            var selection=GameMapImport.Select("231 232");
            MapImportResult[] Run(bool refresh)=>GameMapImport.Run(game,addon,selection,refresh,null,default,reports);
            File.WriteAllBytes(Path.Combine(game,"FFXiMain.dll"),fixture);
            Check(Run(false).All(r=>r.Status=="Imported"),"import installed maps");
            string cache=GameMapImport.Cache(addon),tile=Path.Combine(cache,"231_0.bgr");
            Check(GameMapProjection.Count(cache)==entries.Length,"projection catalog written");
            Check(GameMapProjection.ValidTile(tile)&&File.ReadAllBytes(tile).AsSpan(5,3).SequenceEqual(new byte[]{0,0,255}),"thumbnail BGR");
            File.Delete(tile);
            string output=Path.Combine(GameMapImport.Cache(addon),"231_0.png");
            Check(GameMapDat.ValidPng(output,out int size)&&size==Side,"validated output");
            Check(Run(false).All(r=>r.Status=="Already imported")&&GameMapProjection.ValidTile(tile),"resume and backfill atlas tile");
            Check(File.ReadAllBytes(Path.Combine(game,"FFXiMain.dll")).SequenceEqual(fixture),"DLL untouched");
            var edited=File.ReadAllBytes(output);edited[45]^=1;File.WriteAllBytes(output,edited);
            Check(!GameMapDat.ValidPng(output,out _),"CRC rejects corruption");
            Check(Run(false)[0].Status.StartsWith("ERROR:"),"no silent replacement");
            Check(Run(true).All(r=>r.Status=="Imported"),"explicit refresh");
            Check(File.ReadAllBytes(a).SequenceEqual(original),"source DAT untouched");
            Check(File.ReadAllBytes(Path.Combine(game,"FTABLE.DAT")).SequenceEqual(ft),"source FTABLE untouched");
            Check(!Directory.EnumerateFiles(GameMapImport.Cache(addon),"*.tmp").Any(),"no temporary files");
            Check(Directory.GetFiles(reports,"*.tsv").Length==4,"separate reports");
        }
        finally{Directory.Delete(root,true);}
        Console.WriteLine("Game map catalog, ROM lookup, bitmap/DXT decode, PNG integrity, import, resume, refresh and source preservation passed.");
    }
}
