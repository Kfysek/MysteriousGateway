using System.IO;
using System.Text.RegularExpressions;

namespace MysteriousGateway;

internal static class InstallPaths
{
    internal static string ArchiveFile(string folder,string name)
    {
        string parent=Path.GetFullPath(folder);
        string prefix=Path.EndsInDirectorySeparator(parent)?parent:parent+Path.DirectorySeparatorChar;
        if(string.IsNullOrWhiteSpace(name)||name.Contains(':')||Path.IsPathRooted(name))
            throw new InvalidDataException("Błędna ścieżka archiwum");
        string path=Path.GetFullPath(Path.Combine(parent,name));
        if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||path.Length==prefix.Length)
            throw new InvalidDataException("Błędna ścieżka archiwum");
        return path;
    }

    internal const string DefaultPlugin=@"ClassicUO\Data\Plugins\RazorEnhanced";
    const string Executable="RazorEnhanced.exe";
    static bool IsLink(string path)=>File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    static Version? ReadRazorVersion(string folder)
    {
        string exe=Path.Combine(folder,Executable);
        try{
            if(!File.Exists(exe)||IsLink(folder)||IsLink(exe))return null;
            // Read the assembly metadata only. Never load or execute a candidate.
            var identity=System.Reflection.AssemblyName.GetAssemblyName(exe);
            if(!string.Equals(identity.Name,"RazorEnhanced",StringComparison.OrdinalIgnoreCase))return null;
            return Version.TryParse(System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion,out var v)
                ?v:identity.Version;
        }catch(Exception e) when(e is IOException or BadImageFormatException or UnauthorizedAccessException){
            return null;
        }
    }

    internal static string RazorFolder(string root)=>FindPlugin(root,ReadRazorVersion);

    internal static string FindPlugin(string root,Func<string,Version?> readVersion)
    {
        string standard=Path.Combine(root,DefaultPlugin);
        string plugins=Path.GetDirectoryName(standard)!;
        if(!Directory.Exists(plugins)||readVersion(standard)!=null)return standard;
        try{
            var folders=Directory.EnumerateDirectories(plugins,"*",new EnumerationOptions{
                AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=true});
            var found=folders.Where(path=>!Regex.IsMatch(Path.GetFileName(path),
                    @"(?:^|[ ._-])(?:old|new|bak|backup|backups|kopia)(?:$|[ ._-])",
                    RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                .Select(path=>(path,version:readVersion(path)))
                .Where(x=>x.version!=null)
                .OrderByDescending(x=>x.version)
                .ThenBy(x=>x.path,StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if(found.path!=null)return found.path;
        }catch(IOException){}
        catch(UnauthorizedAccessException){}
        // Don't install over an unrelated binary in the default folder.
        if(!File.Exists(Path.Combine(standard,Executable))&&!File.Exists(Path.Combine(standard,"Razor.exe"))
            &&!(Directory.Exists(standard)&&IsLink(standard)))return standard;
        string fallback=standard+"-MG";
        for(int i=2;Path.Exists(fallback);i++)fallback=standard+"-MG"+i;
        return fallback;
    }
}