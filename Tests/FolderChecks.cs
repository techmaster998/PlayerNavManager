using PlayerNavManager.Services;

internal static class FolderChecks
{
    internal static void Run()
    {
        var root=Directory.CreateTempSubdirectory("playernav-");
        try
        {
            string input=root.CreateSubdirectory("San d'Oria").FullName;
            string output=root.CreateSubdirectory("data").FullName;
            string file=Path.Combine(root.FullName,"settings","folders.json");
            if(FolderDefaults.Load(file)!=new FolderDefaults()) throw new Exception("Unexpected defaults.");
            var saved=FolderDefaults.Save(file,"\""+input+"\"",output);
            if(saved.Obj!=input || saved.Output!=output || FolderDefaults.Load(file)!=saved)
                throw new Exception("Folder settings did not round trip.");
            Directory.Delete(input);
            if(FolderDefaults.Available(saved.Obj)!="" || FolderDefaults.Available(saved.Output)!=output)
                throw new Exception("Unavailable folder did not fall back independently.");
            try { FolderDefaults.Save(file,input,""); throw new Exception("Accepted missing input."); }
            catch(DirectoryNotFoundException) { }
            if(FolderDefaults.Load(file)!=saved) throw new Exception("Lost previous preferences.");
            FolderDefaults.Save(file,"","");
            if(FolderDefaults.Load(file)!=new FolderDefaults()) throw new Exception("Reset failed.");
            File.WriteAllText(file,"{");
            if(FolderDefaults.Load(file)!=new FolderDefaults()) throw new Exception("Invalid JSON blocked startup.");
        }
        finally { root.Delete(true); }
        Console.WriteLine("Folder checks passed.");
    }
}
