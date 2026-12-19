using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PlayerNavManager.Navigation;

internal static class CollisionLayers
{
    // This exporter flattens all map layers into unlabelled OBJ records.
    // Only omit the two verified overlapping terrain copies in the tested
    // Northern San d'Oria layout. Repeated scenery elsewhere can be legitimate.
    public static Source ForBake(Source source)
    {
        const int firstVertex=117557, vertices=772512;
        const int firstFace=110640, faces=863845;
        const string terrain="F752A6FBAF8F7449D5823D58CEF3E36D2C96542D95BD4335D81F9098A0FE29FB";
        if(source.Vertices.Length!=1682382*3 || source.Faces.Length!=1859263*3)
            return source;
        var a=source.Vertices.AsSpan(firstVertex*3,vertices*3);
        var b=source.Vertices.AsSpan((firstVertex+vertices)*3,vertices*3);
        if(!a.SequenceEqual(b) || Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(a)))!=terrain)
            return source;

        var indices=source.Faces;
        int start=firstFace*3, length=faces*3, end=start+2*length;
        for(int i=start;i<start+length;i++)
        {
            int vertex=indices[i];
            if(vertex<firstVertex || vertex>=firstVertex+vertices || indices[i+length]!=vertex+vertices)
                return source;
        }
        // Reject the entire filter if any retained geometry shares these vertices.
        int[] kept=[..indices.AsSpan(0,start),..indices.AsSpan(end)];
        if(kept.Any(i=>i>=firstVertex && i<firstVertex+2*vertices)) return source;
        return source with { Faces=kept };
    }
}
