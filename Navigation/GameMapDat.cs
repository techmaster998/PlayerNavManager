using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PlayerNavManager.Navigation;

// Local, read-only decoder for the game's map texture records. The caller
// resolves numeric file IDs through the installed client's own file tables.
// No game textures are bundled in Manager or in PlayerNav.
internal sealed record GameMapImage(int Width,int Height,byte[] Rgb);

internal static class GameMapDat
{
    private const int HeaderOffset=0x41, HeaderSize=44;
    private static ushort U16(ReadOnlySpan<byte> b,int i)=>BinaryPrimitives.ReadUInt16LittleEndian(b[i..]);
    private static uint U32(ReadOnlySpan<byte> b,int i)=>BinaryPrimitives.ReadUInt32LittleEndian(b[i..]);
    internal static bool SupportedSize(int n)=>n is 256 or 512 or 1024 or 2048 or 4096;

    internal static GameMapImage Decode(Stream source)
    {
        if(!source.CanSeek || source.Length<HeaderOffset+HeaderSize)
            throw new InvalidDataException("Map DAT header is incomplete.");
        source.Position=HeaderOffset;
        Span<byte> header=stackalloc byte[HeaderSize];source.ReadExactly(header);
        int width=checked((int)U32(header,4)),height=checked((int)U32(header,8));
        if(width!=height || !SupportedSize(width))
            throw new InvalidDataException($"Unsupported map canvas: {width} x {height}.");
        uint format=U32(header,40);int depth=U16(header,14);
        var rgb=new byte[checked(width*height*3)];
        using var r=new BinaryReader(source,Encoding.ASCII,true);
        if(format==10)
        {
            DecodeBitmap(r,rgb,width,height,depth);
        }
        else if(format>=0x44585431 && format<=0x44585435)
        {
            // The map texture uses block-compressed color, preceded by an
            // eight-byte record extension. Maps are displayed opaquely.
            source.Seek(8,SeekOrigin.Current);
            DecodeBlocks(r,rgb,width,height,format==0x44585431);
        }
        else throw new InvalidDataException($"Unsupported map texture type 0x{format:X8}.");
        return new(width,height,rgb);
    }

    private static uint Color565(ushort c)
    {
        uint red=(uint)(c>>11)*255/31,green=(uint)((c>>5)&63)*255/63,blue=(uint)(c&31)*255/31;
        return (red<<16)|(green<<8)|blue;
    }
    private static uint Mix(uint a,uint b,int weight,int divisor)
    {
        uint result=0;
        for(int shift=0;shift<=16;shift+=8)
        {
            int value=((int)((a>>shift)&255)*weight+(int)((b>>shift)&255)*(divisor-weight))/divisor;
            result|=(uint)value<<shift;
        }
        return result;
    }
    private static void Put(byte[] dst,int i,uint color)
    {
        dst[i]=(byte)(color>>16);dst[i+1]=(byte)(color>>8);dst[i+2]=(byte)color;
    }
    private static void DecodeBlocks(BinaryReader r,byte[] rgb,int width,int height,bool bc1)
    {
        Span<byte> block=stackalloc byte[16];
        Span<uint> colors=stackalloc uint[4];
        int bytes=bc1?8:16, offset=bytes-8;
        // DXT2/3/4/5 use the same opaque four-color block. Alpha is
        // deliberately ignored here (the cartographic backdrop is solid).
        for(int y=0;y<height;y+=4)
            for(int x=0;x<width;x+=4)
            {
                r.BaseStream.ReadExactly(block[..bytes]);
                ushort a=U16(block,offset),b=U16(block,offset+2);
                colors[0]=Color565(a);colors[1]=Color565(b);
                if(!bc1||a>b)
                {
                    colors[2]=Mix(colors[0],colors[1],2,3);
                    colors[3]=Mix(colors[0],colors[1],1,3);
                }
                else
                {
                    colors[2]=Mix(colors[0],colors[1],1,2);
                    colors[3]=0;
                }
                uint indices=U32(block,offset+4);
                for(int py=0;py<4;py++)
                    for(int px=0;px<4;px++)
                    {
                        uint color=colors[(int)(indices&3)];indices>>=2;
                        Put(rgb,((y+py)*width+x+px)*3,color);
                    }
            }
    }
    private static void DecodeBitmap(BinaryReader r,byte[] rgb,int width,int height,int depth)
    {
        if(depth is not (8 or 16 or 24 or 32)) throw new InvalidDataException($"Unsupported bitmap depth {depth}.");
        var palette=new uint[256];
        if(depth==8)
            for(int i=0;i<palette.Length;i++) palette[i]=r.ReadUInt32()&0xffffff;
        int rowBytes=width*(depth/8);byte[] row=new byte[rowBytes];
        // Unlike the block texture, indexed/raw bitmaps are bottom-up.
        for(int y=height-1;y>=0;y--)
        {
            r.BaseStream.ReadExactly(row);
            for(int x=0;x<width;x++)
            {
                int i=x*(depth/8);
                uint color=depth switch
                {
                    8=>palette[row[i]],
                    16=>Color565(U16(row,i)),
                    _=>((uint)row[i+2]<<16)|((uint)row[i+1]<<8)|row[i]
                };
                Put(rgb,(y*width+x)*3,color);
            }
        }
    }

    private static readonly byte[] Signature=[137,80,78,71,13,10,26,10];
    private static readonly uint[] CrcTable=BuildCrc();
    private static uint[] BuildCrc()
    {
        var table=new uint[256];
        for(uint i=0;i<256;i++)
        {
            uint c=i;
            for(int bit=0;bit<8;bit++) c=(c&1)!=0?0xedb88320u^(c>>1):c>>1;
            table[i]=c;
        }
        return table;
    }
    private static void Chunk(Stream output,ReadOnlySpan<byte> type,ReadOnlySpan<byte> data)
    {
        Span<byte> n=stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(n,(uint)data.Length);output.Write(n);
        output.Write(type);output.Write(data);
        uint crc=0xffffffff;
        foreach(byte b in type) crc=CrcTable[(crc^b)&255]^(crc>>8);
        foreach(byte b in data) crc=CrcTable[(crc^b)&255]^(crc>>8);
        BinaryPrimitives.WriteUInt32BigEndian(n,crc^0xffffffff);output.Write(n);
    }
    internal static void WritePng(Stream output,GameMapImage image,CancellationToken cancel)
    {
        int w=image.Width,h=image.Height;
        if(w!=h||!SupportedSize(w)||image.Rgb.Length!=checked(w*h*3))
            throw new InvalidDataException("Invalid decoded map image.");
        output.Write(Signature);
        Span<byte> header=stackalloc byte[13];header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header,w);
        BinaryPrimitives.WriteInt32BigEndian(header[4..],h);
        header[8]=8;header[9]=2; // 8-bit RGB
        Chunk(output,"IHDR"u8,header);
        using var compressed=new MemoryStream();
        using(var z=new ZLibStream(compressed,CompressionLevel.Optimal,true))
        {
            int stride=w*3;
            for(int y=0;y<h;y++)
            {
                cancel.ThrowIfCancellationRequested();
                z.WriteByte(0);
                z.Write(image.Rgb,y*stride,stride);
            }
        }
        Chunk(output,"IDAT"u8,compressed.GetBuffer().AsSpan(0,checked((int)compressed.Length)));
        Chunk(output,"IEND"u8,ReadOnlySpan<byte>.Empty);
    }
    internal static bool ValidPng(string path,out int size)
    {
        size=0;
        try
        {
            using var f=File.OpenRead(path);
            if(f.Length<45 || f.Length>128_000_000) return false;
            Span<byte> signature=stackalloc byte[8];f.ReadExactly(signature);
            if(!signature.SequenceEqual(Signature)) return false;
            byte[] buffer=new byte[65536];
            Span<byte> chunk=stackalloc byte[8],crcBytes=stackalloc byte[4],info=stackalloc byte[13];
            bool header=false,idat=false;int canvas=0;
            while(f.Position+12<=f.Length)
            {
                f.ReadExactly(chunk);
                uint remaining=BinaryPrimitives.ReadUInt32BigEndian(chunk);
                if(remaining>f.Length-f.Position-4) return false;
                var kind=chunk[4..];
                uint crc=0xffffffff;
                foreach(byte b in kind) crc=CrcTable[(crc^b)&255]^(crc>>8);
                if(!header)
                {
                    if(!kind.SequenceEqual("IHDR"u8)||remaining!=13) return false;
                    f.ReadExactly(info);
                    foreach(byte b in info) crc=CrcTable[(crc^b)&255]^(crc>>8);
                    int w=BinaryPrimitives.ReadInt32BigEndian(info),h=BinaryPrimitives.ReadInt32BigEndian(info[4..]);
                    if(w!=h||!SupportedSize(w)||info[8]!=8||info[9]!=2||info[10]!=0||info[11]!=0||info[12]!=0) return false;
                    canvas=w;header=true;remaining=0;
                }
                else if(kind.SequenceEqual("IDAT"u8)) idat=true;
                else if(!kind.SequenceEqual("IEND"u8)||remaining!=0||!idat) return false;
                while(remaining>0)
                {
                    int n=(int)Math.Min((uint)buffer.Length,remaining);
                    f.ReadExactly(buffer.AsSpan(0,n));
                    for(int i=0;i<n;i++) crc=CrcTable[(crc^buffer[i])&255]^(crc>>8);
                    remaining-=(uint)n;
                }
                f.ReadExactly(crcBytes);
                if(BinaryPrimitives.ReadUInt32BigEndian(crcBytes)!=(crc^0xffffffff)) return false;
                if(kind.SequenceEqual("IEND"u8))
                {
                    if(f.Position!=f.Length) return false;
                    size=canvas;return true;
                }
            }
            return false;
        }
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
}
