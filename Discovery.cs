using Microsoft.Win32;
using System.IO;
using System.Windows;

namespace MysteriousGateway;

public partial class MainWindow
{
    static bool LooksLikeMW(string path) =>
        Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") &&
        new[]{"map1.mul","Cliloc.enu",@"ClassicUO\ClassicUO.exe"}.All(f=>File.Exists(Path.Combine(path,f)));

    static IEnumerable<string> Locations()
    {
        const string product="Ultima Online - MW Shard";
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Path.Combine(local,"Programs",product);
        foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
        foreach(string branch in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"}){
            string? found=null;
            try{
                using var k=hive.OpenSubKey(branch+@"\{401AA331-23E9-4D01-8DA8-6ADD2591B523}_is1");
                found=k?.GetValue("InstallLocation") as string;
            }catch(Exception){}
            if(!string.IsNullOrWhiteSpace(found))yield return found;
        }
        foreach(string f in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)})
            yield return Path.Combine(f,product);
        foreach(var disk in DriveInfo.GetDrives()){
            if(disk.DriveType!=DriveType.Fixed)continue;
            foreach(string prefix in new[]{"","Games","Gry","UO"})
            foreach(string folder in new[]{product,"MW","Mysterious World","UOMW","Ultima Online","UO"})
                yield return Path.Combine(disk.Name,prefix,folder);
        }
    }

    static string? Discover(string? saved,IEnumerable<string> paths)
    {
        if(!string.IsNullOrWhiteSpace(saved)&&LooksLikeMW(saved))return Path.TrimEndingDirectorySeparator(Path.GetFullPath(saved));
        foreach(var candidate in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
            if(LooksLikeMW(candidate))return Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));
        }
        return null;
    }
    void Detect()
    {
        string? saved=null;
        try{saved=File.ReadAllText(Pref).Trim();}catch(Exception){}
        try{root=Discover(saved,Locations())??root;}catch(IOException){}
        ShowPath();
    }
    void ShowPath()
    {
        bool ok=LooksLikeMW(root);
        FolderButton.Content="Narzędzia";
        FolderButton.ToolTip=ok?root:"Wskaż główny katalog Mysterious World";
        Versions.ToolTip=root;
    }
}
