using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;
using Microsoft.Win32;

namespace PlayerNavManager.Navigation;

internal sealed record MapFileId(int Zone,int Map,int FileId);
internal sealed record MapImportResult(int Zone,int Map,int FileId,string Dat,int Size,long Bytes,string Status);

internal sealed class ClientFileTable
{
    private readonly string root;
    private readonly byte[] files,volumes;
    internal ClientFileTable(string game)
    {
        root=Path.GetFullPath(game);
        files=ReadTable(Path.Combine(root,"FTABLE.DAT"));
        volumes=ReadTable(Path.Combine(root,"VTABLE.DAT"));
    }
    private static byte[] ReadTable(string path)
    {
        using var f=File.OpenRead(path);
        if(f.Length>2_000_000||f.Length==0) throw new InvalidDataException($"Invalid file table: {path}");
        byte[] bytes=new byte[checked((int)f.Length)];f.ReadExactly(bytes);return bytes;
    }
    internal string Resolve(int id)
    {
        if(id<0||id>=volumes.Length||id>=(files.Length/2))
            throw new InvalidDataException($"File ID {id} is absent from the installed tables.");
        int volume=volumes[id],entry=BinaryPrimitives.ReadUInt16LittleEndian(files.AsSpan(id*2,2));
        if(volume==0||entry==ushort.MaxValue) throw new InvalidDataException($"File ID {id} is not installed.");
        string rom=volume==1?"ROM":$"ROM{volume}";
        return Path.Combine(root,rom,(entry>>7).ToString(CultureInfo.InvariantCulture),$"{entry&127}.DAT");
    }
}
internal static class GameMapImport
{
    internal static string Reports=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PlayerNavManager","diagnostics","map-import");
    internal static string Cache(string addon)=>Path.Combine(Path.GetFullPath(addon),"data","map-images");
    internal static bool IsGame(string? path)=>!string.IsNullOrWhiteSpace(path)&&
        File.Exists(Path.Combine(path,"FTABLE.DAT"))&&File.Exists(Path.Combine(path,"VTABLE.DAT"));
    internal static string DetectGame()
    {
        if(OperatingSystem.IsWindows())
        {
            try
            {
                using var registry=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry32);
                foreach(string region in new[]{"PlayOnlineUS","PlayOnlineEU","PlayOnline"})
                {
                    using var key=registry.OpenSubKey($"SOFTWARE\\{region}\\InstallFolder");
                    if(key?.GetValue("0001") is string path&&IsGame(path)) return path;
                }
            }
            catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or System.Security.SecurityException){}
        }
        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                                  Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)})
        {
            if(string.IsNullOrWhiteSpace(root)) continue;
            foreach(var path in new[]{Path.Combine(root,"PlayOnline","SquareEnix","FINAL FANTASY XI"),
                                      Path.Combine(root,"Steam","steamapps","common","ffxi","SquareEnix","FINAL FANTASY XI")})
                if(IsGame(path)) return path;
        }
        return "";
    }
    internal static MapFileId[] Catalog()
    {
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MapDats.tsv")
            ??throw new InvalidDataException("Map file ID catalog is missing.");
        using var reader=new StreamReader(stream);
        var rows=new List<MapFileId>();var seen=new HashSet<(int,int)>();
        while(reader.ReadLine() is string line)
        {
            if(line.StartsWith('#')||string.IsNullOrWhiteSpace(line)) continue;
            var cells=line.Split('\t');
            if(cells.Length!=3||!int.TryParse(cells[0],out int z)||!int.TryParse(cells[1],out int m)||
               !int.TryParse(cells[2],out int id)||z<0||m<0||id<0||!seen.Add((z,m)))
                throw new InvalidDataException("Invalid or duplicate map catalog row.");
            rows.Add(new(z,m,id));
        }
        return rows.OrderBy(r=>r.Zone).ThenBy(r=>r.Map).ToArray();
    }
    internal static MapFileId[] Select(string filter)
    {
        var all=Catalog();
        if(string.IsNullOrWhiteSpace(filter)) return all;
        var ids=new HashSet<int>();
        foreach(string part in filter.Split([',',' ',';'],StringSplitOptions.RemoveEmptyEntries))
        {
            if(!int.TryParse(part,out int id)||id<0) throw new ArgumentException("Enter numeric zone IDs separated by commas.");
            ids.Add(id);
        }
        if(ids.Count==0) throw new ArgumentException("Enter at least one zone ID, or leave the filter blank.");
        var result=all.Where(r=>ids.Contains(r.Zone)).ToArray();
        var missing=ids.Except(result.Select(r=>r.Zone)).Order().ToArray();
        if(missing.Length!=0) throw new ArgumentException("No cataloged map for zone(s): "+string.Join(", ",missing));
        return result;
    }
    private static bool Inside(string path,string root)
    {
        path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return path.Equals(root,StringComparison.OrdinalIgnoreCase)||path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    }
    internal static MapImportResult[] Run(string game,string addon,MapFileId[] rows,bool refresh,
        IProgress<MapImportResult>? progress,CancellationToken cancel,string? reportFolder=null)
    {
        if(!IsGame(game)) throw new DirectoryNotFoundException("Choose the FINAL FANTASY XI folder containing FTABLE.DAT and VTABLE.DAT.");
        if(!File.Exists(Path.Combine(addon,"PlayerNav.lua"))) throw new DirectoryNotFoundException("Select an installed PlayerNav addon directory in the Installation tab.");
        string destination=Cache(addon);
        if(Inside(destination,game)) throw new InvalidOperationException("The map cache must not be inside the game's installation folder.");
        // Never follow an existing cache-directory link into game files.
        var info=new DirectoryInfo(destination);
        for(DirectoryInfo? d=info;d!=null;d=d.Parent)
            if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Map import destination contains a directory link; choose a normal local addon directory.");
        var table=new ClientFileTable(game);
        Directory.CreateDirectory(destination);
        reportFolder??=Reports;Directory.CreateDirectory(reportFolder);
        string report=Path.Combine(reportFolder,$"map-import-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.tsv");
        using var log=new StreamWriter(report){AutoFlush=true};
        log.WriteLine("zone\tmap\tfile_id\tdat\tpixels\tbytes\tstatus");
        GameMapProjection.Import(game,destination,Catalog(),cancel);
        var results=new List<MapImportResult>();
        foreach(var row in rows)
        {
            cancel.ThrowIfCancellationRequested();
            string dat="",status;int size=0;long bytes=0;
            string target=Path.Combine(destination,$"{row.Zone}_{row.Map}.png");
            string? temp=null;
            string tile=Path.ChangeExtension(target,".bgr");
            try
            {
                if(File.Exists(target)&&(File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Existing output is a file link; left untouched.");
                dat=table.Resolve(row.FileId);
                bool isExisting=File.Exists(target);
                if(!refresh&&GameMapDat.ValidPng(target,out size))
                {
                    if(!GameMapProjection.ValidTile(tile))
                    {
                        using var source=new FileStream(dat,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                        GameMapProjection.WriteTile(tile,GameMapDat.Decode(source),cancel);
                    }
                    bytes=new FileInfo(target).Length;status="Already imported";
                }
                else if(isExisting&&!refresh)
                    throw new IOException("Existing image is not a valid full map; choose Refresh to replace the generated cache file.");
                else
                {
                    using var f=new FileStream(dat,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                    var image=GameMapDat.Decode(f);
                    size=image.Width;
                    GameMapProjection.WriteTile(tile,image,cancel);
                    cancel.ThrowIfCancellationRequested();
                    temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        GameMapDat.WritePng(output,image,cancel);
                    if(!GameMapDat.ValidPng(temp,out int validated)||validated!=size)
                        throw new InvalidDataException("Generated PNG failed validation.");
                    cancel.ThrowIfCancellationRequested();
                    File.Move(temp,target,refresh);
                    bytes=new FileInfo(target).Length;
                    status="Imported";
                }
            }
            catch(OperationCanceledException){throw;}
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
            {status="ERROR: "+ex.Message;}
            finally {if(temp!=null&&File.Exists(temp)) File.Delete(temp);}
            var item=new MapImportResult(row.Zone,row.Map,row.FileId,dat,size,bytes,status);
            results.Add(item);progress?.Report(item);
            string clean(string s)=>s.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            log.WriteLine(FormattableString.Invariant($"{item.Zone}\t{item.Map}\t{item.FileId}\t{clean(dat)}\t{size}\t{bytes}\t{clean(status)}"));
        }
        return results.ToArray();
    }
}
