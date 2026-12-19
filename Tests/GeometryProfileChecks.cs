using PlayerNavManager.Navigation;

internal static class GeometryProfileChecks
{
    internal static void Run()
    {
        float[] v=[0,0,0, 1,0,0, 0,0,1, 0,1100,0, 1,1100,0, 0,1100,1];
        int[] f=[0,1,2, 3,4,5];
        var rows=new List<(string Stage,string Details)>();
        GeometryProfile.Report(v,f,(stage,details)=>rows.Add((stage,details)));
        if(!rows.Any(r=>r.Stage=="GEOMETRY_SUMMARY" && r.Details.Contains("components=2")) ||
           rows.Count(r=>r.Stage=="GEOMETRY_COMPONENT")!=2 ||
           !rows.Any(r=>r.Stage=="GEOMETRY_ELEVATION" && r.Details.Contains("y_min=1100;")))
            throw new Exception("Geometry profiling missed disconnected elevated geometry.");
        var attempts=new List<(float Error,float Cell)>();
        int recovered=BakeRecovery.Contours((partition,error,cell)=>{
            attempts.Add((error,cell));
            if(attempts.Count==1) throw new InvalidDataException("Bad outline");
            if(attempts.Count<4) throw new InvalidDataException("Too many vertices");
            return 42;
        },.35f,null);
        if(recovered!=42 || !attempts.SequenceEqual(new (float,float)[]{(1.1f,.35f),(.5f,.35f),(1.1f,.35f),(1.1f,.4f)}))
            throw new Exception("Unexpected complexity recovery sequence.");
        var demo=Source.Demo();
        var shifted=demo.Vertices.Select((value,i)=>i%3==1?value+1100:value).ToArray();
        var tall=new Source("Separated floors",[..demo.Vertices,..shifted],
            [..demo.Faces,..demo.Faces.Select(i=>i+demo.Vertices.Length/3)]);
        var mesh=Baker.Build(tall,new(Detail:true));
        if(mesh.Detail==null || mesh.Detail.Length!=mesh.Polygons.Length ||
            !mesh.Vertices.Any(p=>p.Z < -1090) || !mesh.Vertices.Any(p=>Math.Abs(p.Z)<2))
            throw new Exception("Separated elevation recovery lost a floor.");
        using(var stream=new MemoryStream()) { Cache.Write(stream,mesh); stream.Position=0; Cache.Read(stream); }
        string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try
        {
            string path;
            using(var profile=new BakeProfile(dir,1,1,new()))
            {
                path=profile.PathName;
                try
                {
                    Baker.Build(new Source("Tall test",[0,0,0, 1,1100,0, 0,0,1],[0,1,2]),new(),new BakeProbe(profile,"Tall test"));
                    throw new Exception("Expected elevation rejection.");
                }
                catch(InvalidDataException ex) when(ex.Message.Contains("elevation spans")) {}
            }
            var log=File.ReadAllText(path);
            if(!log.Contains("GEOMETRY_FAILURE") || !log.Contains("GEOMETRY_SUMMARY") ||
               log.Contains("GEOMETRY_DIAGNOSTIC_ERROR"))
                throw new Exception("Failure diagnostics missing from profile.");
        }
        finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
    }
}
