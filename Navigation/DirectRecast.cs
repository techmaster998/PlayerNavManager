using DotRecast.Core;
using DotRecast.Core.Numerics;
using DotRecast.Recast;
using DotRecast.Recast.Geom;

namespace PlayerNavManager.Navigation;

// Non-tiled input only: no convex volumes, off-mesh links or spatial queries.
internal static class DirectRecast
{
    internal static (RcVec3f Min,RcVec3f Max) Bounds(float[] vertices)
    {
        var lo=new RcVec3f(vertices[0],vertices[1],vertices[2]);
        var hi=lo;
        for(int i=3;i<vertices.Length;i+=3)
        {
            var v=new RcVec3f(vertices[i],vertices[i+1],vertices[i+2]);
            lo=RcVec3f.Min(lo,v);
            hi=RcVec3f.Max(hi,v);
        }
        return (lo,hi);
    }

    internal static RcBuilderResult Build(float[] vertices,int[] faces,RcBuilderConfig bcfg)
    {
        var cfg=bcfg.cfg;
        if(cfg.UseTiles) throw new InvalidOperationException("Direct rasterization requires a non-tiled build.");
        var ctx=new RcContext();
        var solid=new RcHeightfield(bcfg.width,bcfg.height,bcfg.bmin,bcfg.bmax,cfg.Cs,cfg.Ch,cfg.BorderSize);
        int count=faces.Length/3;
        var areas=RcRecast.MarkWalkableTriangles(ctx,cfg.WalkableSlopeAngle,vertices,faces,count,cfg.WalkableAreaMod);
        RcRasterizations.RasterizeTriangles(ctx,vertices,faces,areas,count,solid,cfg.WalkableClimb);
        // RcBuilder explicitly supports null geometry when there are no convex volumes.
        return new RcBuilder().Build(ctx,bcfg.tileX,bcfg.tileZ,null!,cfg,solid,false);
    }
}
