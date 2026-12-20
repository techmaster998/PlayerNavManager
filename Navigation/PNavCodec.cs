using System.Buffers.Binary;
using System.IO.Compression;
namespace PlayerNavManager.Navigation;

internal enum CompressionProfile { Fast, Compact }

// PNC1 is a storage envelope, not a new geometry format. The decoded bytes
// are identical to the legacy PNAV file (and retain its world-index hash).
internal static class PNavCodec
{
    internal const int MaxRaw=64_000_000, Block=65_536, MaxStored=64_020_000;
    private const uint FastFlag=0x80000000;
    private static void Require(bool ok)
    {
        if(!ok) throw new InvalidDataException("Invalid compressed PNAV; reconvert from the original.");
    }
    internal static byte[] Read(string path)
    {
        using var s=File.OpenRead(path);
        return Decode(s);
    }
    internal static Stream OpenPayload(string path)
    {
        var f=File.OpenRead(path);
        try
        {
            Span<byte> header=stackalloc byte[4];f.ReadExactly(header);f.Position=0;
            if(header.SequenceEqual("PNAV"u8))
            {
                Require(f.Length>=10 && f.Length<=MaxRaw);
                return f;
            }
            var decoded=Decode(f);f.Dispose();
            return new MemoryStream(decoded,false);
        }
        catch { f.Dispose();throw; }
    }
    internal static bool IsEnvelope(ReadOnlySpan<byte> bytes) => bytes.StartsWith("PNC1"u8);
    internal static byte[] Decode(Stream input)
    {
        Require(input.CanSeek && input.Length-input.Position is >=10 and <=MaxStored);
        using var r=new BinaryReader(input,System.Text.Encoding.UTF8,true);
        var header=r.ReadBytes(4);
        if(header.AsSpan().SequenceEqual("PNAV"u8))
        {
            input.Position-=4;
            Require(input.Length-input.Position<=MaxRaw);
            return r.ReadBytes(checked((int)(input.Length-input.Position)));
        }
        Require(IsEnvelope(header));
        int size=r.ReadInt32();Require(size is >=10 and <=MaxRaw);
        var raw=new byte[size];
        for(int pos=0;pos<size;)
        {
            int length=r.ReadInt32();uint field=r.ReadUInt32(),hash=r.ReadUInt32();
            bool fast=(field&FastFlag)!=0;
            int stored=checked((int)(field&~FastFlag));
            Require(length==Math.Min(Block,size-pos) && stored>0 && stored<=length && (!fast||stored<length));
            var data=r.ReadBytes(stored);Require(data.Length==stored);
            var output=raw.AsSpan(pos,length);
            if(stored==length) data.AsSpan().CopyTo(output);
            else if(fast) DecodeLz4(data,output);
            else
            {
                using var source=new MemoryStream(data,false);
                using var zip=new DeflateStream(source,CompressionMode.Decompress);
                zip.ReadExactly(output);
                Require(zip.ReadByte()==-1 && source.Position==source.Length);
            }
            Require(Adler(output)==hash);
            pos+=length;
        }
        Require(input.Position==input.Length && raw.AsSpan().StartsWith("PNAV"u8));
        return raw;
    }
    internal static byte[] Encode(byte[] raw,CompressionProfile profile,CancellationToken cancel=default)
    {
        Require(raw.Length is >=10 and <=MaxRaw && raw.AsSpan().StartsWith("PNAV"u8));
        using var output=new MemoryStream();
        using var w=new BinaryWriter(output,System.Text.Encoding.UTF8,true);
        w.Write("PNC1"u8);w.Write(raw.Length);
        for(int p=0;p<raw.Length;p+=Block)
        {
            cancel.ThrowIfCancellationRequested();
            var part=raw.AsSpan(p,Math.Min(Block,raw.Length-p));
            byte[] compressed;
            if(profile==CompressionProfile.Fast) compressed=EncodeLz4(part);
            else
            {
                using var buffer=new MemoryStream();
                using(var zip=new DeflateStream(buffer,CompressionLevel.SmallestSize,true)) zip.Write(part);
                compressed=buffer.ToArray();
            }
            w.Write(part.Length);
            if(compressed.Length<part.Length)
            {
                w.Write((uint)compressed.Length|(profile==CompressionProfile.Fast?FastFlag:0u));
                w.Write(Adler(part));w.Write(compressed);
            }
            else
            {
                w.Write((uint)part.Length);w.Write(Adler(part));w.Write(part);
            }
        }
        return output.Length<raw.Length?output.ToArray():raw;
    }
    // Call only after successfully decoding and comparing the target.
    // This inspection avoids re-encoding already verified files on resume.
    internal static bool HasProfile(string path,CompressionProfile profile)
    {
        using var stream=File.OpenRead(path);
        using var r=new BinaryReader(stream);
        if(!IsEnvelope(r.ReadBytes(4))) return false;
        int remaining=r.ReadInt32();
        while(remaining>0)
        {
            int raw=r.ReadInt32();uint field=r.ReadUInt32();r.ReadUInt32();
            int stored=checked((int)(field&~FastFlag));
            if(stored<raw && ((field&FastFlag)!=0)!=(profile==CompressionProfile.Fast)) return false;
            stream.Position+=stored;remaining-=raw;
        }
        return true;
    }
    internal static bool IsRawFile(string path)
    {
        using var f=File.OpenRead(path);
        Span<byte> header=stackalloc byte[4];f.ReadExactly(header);
        return header.SequenceEqual("PNAV"u8);
    }
    private static uint Adler(ReadOnlySpan<byte> data)
    {
        uint a=1,b=0;
        foreach(byte value in data) { a=(a+value)%65521;b=(b+a)%65521; }
        return (b<<16)|a;
    }
    private static int Hash(ReadOnlySpan<byte> data,int p) =>
        (int)(unchecked(BinaryPrimitives.ReadUInt32LittleEndian(data[p..])*2654435761u)>>16);
    // Bounded hash chain, no native dependencies. Leave the standard LZ4
    // final five literals and final match-start margin.
    private static byte[] EncodeLz4(ReadOnlySpan<byte> data)
    {
        var head=new int[65536];Array.Fill(head,-1);
        var prev=new int[data.Length];
        using var output=new MemoryStream();
        int anchor=0,p=0;
        while(p+12<=data.Length)
        {
            int hash=Hash(data,p),candidate=head[hash];prev[p]=candidate;head[hash]=p;
            int best=0,offset=0,max=data.Length-p-5;
            for(int steps=0;candidate>=0 && p-candidate<=65535 && steps<96;steps++,candidate=prev[candidate])
            {
                if(data[candidate]!=data[p] || data[candidate+best]!=data[p+best]) continue;
                if(!data.Slice(candidate,4).SequenceEqual(data.Slice(p,4))) continue;
                int length=4;
                while(length<max && data[candidate+length]==data[p+length]) length++;
                if(length>best) { best=length;offset=p-candidate;if(best==max) break; }
            }
            if(best<4) { p++;continue; }
            int literal=p-anchor,match=best-4;
            output.WriteByte((byte)((Math.Min(literal,15)<<4)|Math.Min(match,15)));
            Extra(output,literal);output.Write(data.Slice(anchor,literal));
            output.WriteByte((byte)offset);output.WriteByte((byte)(offset>>8));Extra(output,match);
            int end=p+best;
            for(int j=p+1;j<end && j+4<=data.Length;j++)
            {
                hash=Hash(data,j);prev[j]=head[hash];head[hash]=j;
            }
            p=anchor=end;
        }
        int remaining=data.Length-anchor;
        output.WriteByte((byte)(Math.Min(remaining,15)<<4));Extra(output,remaining);
        output.Write(data[anchor..]);return output.ToArray();
    }
    private static void Extra(Stream output,int length)
    {
        if(length<15) return;
        length-=15;
        while(length>=255) {output.WriteByte(255);length-=255;}
        output.WriteByte((byte)length);
    }
    private static int Length(ReadOnlySpan<byte> data,ref int p,int length,int maximum)
    {
        if(length==15)
        {
            int v;
            do { Require(p<data.Length);v=data[p++];length+=v;Require(length<=maximum); } while(v==255);
        }
        return length;
    }
    private static void DecodeLz4(ReadOnlySpan<byte> data,Span<byte> output)
    {
        int p=0,n=0;
        while(p<data.Length)
        {
            int token=data[p++],length=Length(data,ref p,token>>4,output.Length);
            Require(length<=data.Length-p && length<=output.Length-n);
            data.Slice(p,length).CopyTo(output[n..]);p+=length;n+=length;
            if(p==data.Length) break;
            Require(p+2<=data.Length);
            int offset=BinaryPrimitives.ReadUInt16LittleEndian(data[p..]);p+=2;
            length=Length(data,ref p,token&15,output.Length)+4;
            Require(offset>0 && offset<=n && length<=output.Length-n);
            for(int j=0;j<length;j++) output[n+j]=output[n+j-offset];
            n+=length;
        }
        Require(n==output.Length);
    }
}
