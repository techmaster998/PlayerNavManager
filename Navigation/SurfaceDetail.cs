using System.Numerics;
using DotRecast.Recast;

namespace PlayerNavManager.Navigation;

// Per-polygon height triangles, independent of the navigation graph.
// PNAV v2 appends one block per polygon: ushort vertex count, ushort triangle
// count, XYZ float vertices, then three byte local indices per triangle.
internal sealed record SurfaceDetail(Vector3[] Vertices, byte[] Triangles)
{
    internal static SurfaceDetail[] FromRecast(RcPolyMeshDetail d,int count)
    {
        if(d==null || d.nmeshes!=count) throw new InvalidDataException("Missing Recast detail.");
        var result=new SurfaceDetail[count];
        for(int i=0;i<count;i++)
        {
            int start=d.meshes[4*i], nv=d.meshes[4*i+1], first=d.meshes[4*i+2], nt=d.meshes[4*i+3];
            if(nv<3 || nv>256 || nt<1 || nt>512) throw new InvalidDataException("Invalid detail counts.");
            var v=new Vector3[nv]; var t=new byte[nt*3];
            for(int j=0;j<nv;j++)
            {
                int k=3*(start+j);
                v[j]=new(d.verts[k],-d.verts[k+2],-d.verts[k+1]);
            }
            for(int j=0;j<nt;j++) for(int k=0;k<3;k++)
                t[3*j+k]=checked((byte)d.tris[4*(first+j)+k]);
            result[i]=new(v,t); result[i].Validate();
        }
        return result;
    }
    private void Validate()
    {
        if(Vertices.Length is <3 or >256 || Triangles.Length is <3 or >1536 ||
           Triangles.Length%3!=0 || Triangles.Any(i=>i>=Vertices.Length) ||
           Vertices.Any(v=>!float.IsFinite(v.LengthSquared()) || v.LengthSquared()>4e10f))
            throw new InvalidDataException("Invalid surface detail.");
    }
    internal static void Write(BinaryWriter w,SurfaceDetail[] detail,int count)
    {
        if(detail.Length!=count) throw new InvalidDataException("Detail count mismatch.");
        foreach(var d in detail)
        {
            d.Validate(); w.Write((ushort)d.Vertices.Length);w.Write((ushort)(d.Triangles.Length/3));
            foreach(var v in d.Vertices){w.Write(v.X);w.Write(v.Y);w.Write(v.Z);}
            w.Write(d.Triangles);
        }
    }
    internal static SurfaceDetail[] Read(BinaryReader r,int count)
    {
        var result=new SurfaceDetail[count];
        for(int i=0;i<count;i++)
        {
            int nv=r.ReadUInt16(),nt=r.ReadUInt16();
            if(nv is <3 or >256 || nt is <1 or >512) throw new InvalidDataException("Invalid detail counts.");
            var v=new Vector3[nv];
            for(int j=0;j<nv;j++) v[j]=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var t=r.ReadBytes(nt*3);
            if(t.Length!=nt*3) throw new EndOfStreamException();
            result[i]=new(v,t);result[i].Validate();
        }
        return result;
    }
    internal float? Sample(float x,float y)
    {
        for(int i=0;i<Triangles.Length;i+=3)
        {
            var a=Vertices[Triangles[i]];var u=Vertices[Triangles[i+1]]-a;var v=Vertices[Triangles[i+2]]-a;
            float det=u.X*v.Y-u.Y*v.X;
            if(Math.Abs(det)<1e-7f) continue;
            float s=((x-a.X)*v.Y-(y-a.Y)*v.X)/det;
            float t=(u.X*(y-a.Y)-u.Y*(x-a.X))/det;
            if(s>=-.00001f && t>=-.00001f && s+t<=1.00001f) return a.Z+s*u.Z+t*v.Z;
        }
        return null;
    }
}
