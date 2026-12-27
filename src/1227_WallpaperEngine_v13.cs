using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Immersion {
    internal static partial class SteamWallpaper {
        const string AppId="431960";
        const string Store="https://store.steampowered.com/app/431960/Wallpaper_Engine/";
        static readonly Regex Field=new Regex(@"^\s*""(?<key>[^""]+)""\s+""(?<value>[^""]*)""",RegexOptions.CultureInvariant);

        static string ReadRoot(string key,string name){
            try{return Registry.GetValue(key,name,null) as string;}
            catch(System.Security.SecurityException){return null;}
            catch(UnauthorizedAccessException){return null;}
            catch(IOException){return null;}
        }
        static IEnumerable<KeyValuePair<string,string>> Fields(string path){
            var file=new FileInfo(path);
            if(!file.Exists || file.Length>4194304)yield break;
            foreach(string line in File.ReadLines(path)){
                var match=Field.Match(line);
                if(match.Success)yield return new KeyValuePair<string,string>(
                    match.Groups["key"].Value.ToLowerInvariant(),match.Groups["value"].Value.Replace(@"\\",@"\"));
            }
        }
        static void AddRoot(HashSet<string> roots,string path){
            // Steam libraries are local volumes. Never follow network paths from metadata.
            if(String.IsNullOrWhiteSpace(path) || path.Length<3 || path[1]!=':' ||
                (path[2]!='\\' && path[2]!='/'))return;
            try{
                var full=Path.GetFullPath(path);
                if(new DriveInfo(full.Substring(0,3)).DriveType!=DriveType.Network)
                    roots.Add(full.TrimEnd('\\')+"\\");
            }catch(ArgumentException){}catch(NotSupportedException){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        static HashSet<string> Libraries(string[] steamRoots){
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var root in steamRoots)AddRoot(roots,root);
            foreach(var root in new List<string>(roots)){
                foreach(var dir in new[]{"steamapps","config"}){
                    try{
                        foreach(var pair in Fields(Path.Combine(root,dir,"libraryfolders.vdf"))){
                            int index;
                            if(pair.Key=="path" || int.TryParse(pair.Key,out index))AddRoot(roots,pair.Value);
                        }
                    }catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }
            return roots;
        }
        internal static bool Detect(params string[] steamRoots){
            return Installation(steamRoots)!=null;
        }
        internal static string Installation(params string[] steamRoots){
            foreach(var root in Libraries(steamRoots)){
                try{
                    string apps=Path.Combine(root,"steamapps");
                    bool correct=false;
                    string folder=null;
                    foreach(var pair in Fields(Path.Combine(apps,"appmanifest_"+AppId+".acf"))){
                        if(pair.Key=="appid")correct=pair.Value==AppId;
                        if(pair.Key=="installdir")folder=pair.Value;
                    }
                    if(!correct || String.IsNullOrWhiteSpace(folder) || folder=="." || folder==".." ||
                        folder.IndexOfAny(Path.GetInvalidFileNameChars())>=0)continue;
                    var path=Path.Combine(apps,"common",folder);
                    foreach(var name in new[]{"launcher.exe","wallpaper32.exe","wallpaper64.exe"})
                        if(File.Exists(Path.Combine(path,name)))return path;
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            }
            return null;
        }
        internal static string[] Roots(){
            return new[]{ReadRoot(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath"),
                ReadRoot(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath"),
                ReadRoot(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam","InstallPath"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam")};
        }
        internal static bool Installed(){return Detect(Roots());}
        internal static string[] WatchFolders(){
            var result=new List<string>();
            foreach(var root in Libraries(Roots())){
                string apps=Path.Combine(root,"steamapps");
                string path=Path.Combine(apps,"workshop");
                // Watch just the parent for the first workshop download in a new library.
                if(Directory.Exists(path))result.Add(path);
                else if(Directory.Exists(apps))result.Add(apps);
            }
            return result.ToArray();
        }
        internal static bool IsWorkshopChange(string name,WatcherChangeTypes kind){
            if(String.IsNullOrEmpty(name))return false;
            var parts=name.Split('\\','/');
            if(parts.Length==1 && name.Equals("workshop",StringComparison.OrdinalIgnoreCase))return true;
            if(!parts[0].Equals("content",StringComparison.OrdinalIgnoreCase))return false;
            if(parts.Length==1)return kind!=WatcherChangeTypes.Changed;
            if(parts[1]!=AppId || parts.Length>4)return false;
            if(parts.Length<4)return kind!=WatcherChangeTypes.Changed;
            if(kind!=WatcherChangeTypes.Changed)return true;
            return parts[3].Equals("project.json",StringComparison.OrdinalIgnoreCase) ||
                parts[3].StartsWith("preview.",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool Open(bool installed,Func<string,bool> open){
            // Only allow fixed Steam targets. Never execute a path from a manifest.
            if(installed)return open("steam://run/"+AppId);
            return open("steam://store/"+AppId) || open(Store);
        }
    }

    internal partial class Main {
        Button steamEntry;
        bool steamOpening;
        void AddSteamEntry(Grid section){
            var entry=UI.Btn("",delegate{OpenSteamWallpaper();},false,108);
            steamEntry=entry;
            entry.Height=34;
            entry.HorizontalAlignment=HorizontalAlignment.Right;
            UI.Space(entry,0,0,10,12);
            var row=UI.Row();
            row.Children.Add(Glyph("M2 3 H22 V17 H2 Z M8 21 H16 M12 17 V21 M3 14 L9 8 L14 13 L18 9 L22 13",16,"#C4E9FF"));
            var state=UI.T("检测中",12,"#CBE2FA");UI.Space(state,7);row.Children.Add(state);
            entry.Content=row;
            AutomationProperties.SetName(entry,"打开 Wallpaper Engine 或前往 Steam 商店");
            section.Children.Add(entry);
            UpdateSteamEntry(entry,state);
        }
        async void UpdateSteamEntry(Button entry,TextBlock state){
            bool installed=!testing && await Task.Run(()=>SteamWallpaper.Installed());
            if(steamEntry!=entry || page!=1 || closing)return;
            state.Text=installed?"打开引擎":"Steam 商店";
            state.Foreground=UI.B(installed?"#A8F8DD":"#CBE2FA");
            entry.ToolTip=installed?"通过 Steam 打开 Wallpaper Engine":"前往 Steam 查看 Wallpaper Engine";
            AutomationProperties.SetHelpText(entry,(string)entry.ToolTip);
        }
        async void OpenSteamWallpaper(){
            if(testing || steamOpening || steamEntry==null)return;
            steamOpening=true;
            var entry=steamEntry;
            try{
                bool installed=await Task.Run(()=>SteamWallpaper.Installed());
                if(closing || !IsVisible || page!=1 || entry!=steamEntry)return;
                if(!SteamWallpaper.Open(installed,OpenLink))
                    Notify(installed?"无法打开 Wallpaper Engine，请检查 Steam 客户端。":"无法打开 Steam 商店，请检查浏览器或 Steam。");
            }finally{steamOpening=false;}
        }
    }
}
