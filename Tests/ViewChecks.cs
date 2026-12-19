using PlayerNavManager.Navigation;
using System.Numerics;

internal static class ViewChecks
{
    internal static void Run(Surface demo,string[] args)
    {
        var choices=MapChoice.Build(demo,null);
        if(choices.Count!=3 || choices[1].Ids!.Count!=22) throw new Exception("Unexpected demo regions.");
        var mesh=demo;
        if(args is ["--maps",var pnav,var index])
        {
            using var f=File.OpenRead(pnav);
            mesh=Cache.Read(f);
            using var data=new MemoryStream();
            Cache.Write(data,mesh);
            var ids=MapChoice.Read(index,data,mesh.Polygons.Length) ?? throw new Exception("Failed to read Lua map index.");
            var options=MapChoice.Build(mesh,ids);
            if(options.Count(c=>c.Label.StartsWith("Map "))!=2) throw new Exception("Expected mock map pair.");
            data.Position=10;data.WriteByte((byte)(data.GetBuffer()[10]^1));
            if(MapChoice.Read(index,data,mesh.Polygons.Length)!=null) throw new Exception("Accepted stale map index.");
        }
        var camera=new Orbit();
        var visible=Enumerable.Range(0,mesh.Polygons.Length).ToArray();
        camera.Fit(mesh,visible);
        foreach(float yaw in new[]{0f,.9f,3.14f})
        {
            camera.Yaw=yaw;
            camera.Render(mesh,visible,860,680,i=>i+1,true,null);
            int hits=0;
            for(int x=0;x<860;x+=5)
                for(int y=0;y<680;y+=5)
                {
                    int id=camera.Pick(x,y,out var v);
                    if(id<0) continue;
                    var projected=camera.Project(v);
                    if(Math.Abs(projected.X-x-.5f)>.001f || Math.Abs(projected.Y-y-.5f)>.001f ||
                       Math.Abs(Elevation.At(mesh,id,v.X,v.Y)-v.Z)>.025f)
                        throw new Exception("3D picking error.");
                    hits++;
                }
            if(hits<50) throw new Exception("No visible 3D surface.");
        }
        var stack=new Surface([new(-2,-2,0),new(2,-2,0),new(0,2,0),new(-2,-2,-1),new(2,-2,-1),new(0,2,-1)],
            [new([0,1,2],[-1,-1,-1]),new([3,4,5],[-1,-1,-1])]);
        camera.Tilt=1.57079f;
        camera.Fit(stack,[0,1]);
        camera.Render(stack,[1,0],300,300,i=>i,false,null);
        if(camera.Pick(150,150,out _)!=1) throw new Exception("Occluded floor selected.");
        Console.WriteLine("Map and orbit checks passed.");
    }
}
