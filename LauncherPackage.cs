using System.IO;
using System.IO.Compression;

namespace MysteriousGateway;

internal static class LauncherPackage
{
    internal const string Url="https://github.com/ClassicUO/deploy/releases/latest/download/ClassicUOLauncher-win-x64-release.zip";
    internal const string Exe="ClassicUOLauncher.exe";
    internal static void Install(string zip,string target,CancellationToken cancel)
    {
        using var archive=ZipFile.OpenRead(zip);
        if(archive.Entries.Count>2048 || archive.Entries.Sum(e=>e.Length)>512L*1024*1024)
            throw new InvalidDataException("Zbyt duża paczka launchera.");
        var candidates=archive.Entries.Where(e=>e.Name.Equals(Exe,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(candidates.Length!=1)throw new InvalidDataException("Nie rozpoznano paczki ClassicUOLauncher.");
        using(var input=candidates[0].Open()){
            if(input.ReadByte()!='M'||input.ReadByte()!='Z')throw new InvalidDataException("Nieprawidłowy plik launchera.");
        }
        var stage=Directory.CreateDirectory(target+".tmp-"+Guid.NewGuid().ToString("N"));
        try{
            archive.ExtractToDirectory(stage.FullName);
            var file=InstallPaths.ArchiveFile(stage.FullName,candidates[0].FullName);
            cancel.ThrowIfCancellationRequested();
            Directory.Move(Path.GetDirectoryName(file)!,target);
        }finally{
            if(Directory.Exists(stage.FullName))Directory.Delete(stage.FullName,true);
        }
    }
}
