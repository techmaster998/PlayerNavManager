using System.Text.Json;

namespace PlayerNavManager.Services;

internal sealed record FolderDefaults(string Obj="", string Output="")
{
    public static string SettingsFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PlayerNavManager","folders.json");

    public static FolderDefaults Load(string file)
    {
        try
        {
            if(File.Exists(file))
                return JsonSerializer.Deserialize<FolderDefaults>(File.ReadAllText(file)) ?? new();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public static string Available(string path) => Directory.Exists(path) ? path : "";

    private static string Validate(string value,string label)
    {
        string path=Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
        if(path.Length==0) return "";
        if(!Path.IsPathFullyQualified(path) || !Directory.Exists(path))
            throw new DirectoryNotFoundException($"Choose an existing {label} folder or leave it blank.");
        return Path.GetFullPath(path);
    }

    public static FolderDefaults Save(string file,string obj,string output)
    {
        var folders=new FolderDefaults(Validate(obj,"OBJ"),Validate(output,"PNAV output"));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(folders));
            File.Move(temp,file,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        return folders;
    }
}
