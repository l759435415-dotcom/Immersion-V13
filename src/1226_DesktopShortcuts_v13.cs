using System;
using System.Collections.Generic;
using System.IO;

namespace Immersion {
    internal static class HomeShortcut {
        static int checking;

        // Run only for interactive opens, including a second launch while in the tray.
        internal static async void Ensure(Action<string> notify){
            if(System.Threading.Interlocked.Exchange(ref checking,1)!=0)return;
            try{
                await System.Threading.Tasks.Task.Run(delegate{
                    CreateOrFind(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        System.Reflection.Assembly.GetExecutingAssembly().Location);
                });
            }catch(Exception){
                notify("桌面快捷方式创建失败，请检查桌面写入权限后重新打开沉浸。");
            }finally{System.Threading.Interlocked.Exchange(ref checking,0);}
        }

        // Repair links created by this app, but never replace an unrelated desktop item.
        internal static string CreateOrFind(string desktop,string exe){
            if(!Directory.Exists(desktop))throw new DirectoryNotFoundException();
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            string path=null;
            foreach(var existing in Directory.EnumerateFiles(desktop,"Immersion*.lnk",SearchOption.TopDirectoryOnly)){
                try{
                    dynamic link=shell.CreateShortcut(existing);
                    string target=link.TargetPath;
                    bool same=String.Equals(target,exe,StringComparison.OrdinalIgnoreCase);
                    if(link.Description=="Immersion V13" && link.Arguments=="--home" &&
                       (same || String.Equals(Path.GetDirectoryName(target),Path.GetDirectoryName(exe),StringComparison.OrdinalIgnoreCase))){
                        path=existing;
                        if(same)break;
                    }else if(same && String.IsNullOrEmpty((string)link.Arguments))return existing;
                }catch(Exception){ /* Ignore unreadable shortcuts. */ }
            }
            bool created=path==null;
            for(int i=0;created && i<100;i++){
                string name=i==0?"Immersion":i==1?"Immersion V13":"Immersion V13 ("+i+")";
                string candidate=Path.Combine(desktop,name+".lnk");
                if(!File.Exists(candidate) && !Directory.Exists(candidate)){path=candidate;break;}
            }
            if(path==null)throw new IOException();
            string icon=ShellIdentity.IconPath(exe)+",0";
            dynamic shortcut=shell.CreateShortcut(path);
            if(created || !String.Equals((string)shortcut.TargetPath,exe,StringComparison.OrdinalIgnoreCase) ||
                !String.Equals((string)shortcut.IconLocation,icon,StringComparison.OrdinalIgnoreCase)){
                shortcut.TargetPath=exe;
                shortcut.WorkingDirectory=Path.GetDirectoryName(exe);
                shortcut.IconLocation=icon;
                shortcut.Description="Immersion V13";
                shortcut.Arguments="--home";
                if(created && (File.Exists(path) || Directory.Exists(path)))throw new IOException();
                shortcut.Save();
            }
            if(!File.Exists(path))throw new IOException();
            try{ShellIdentity.Stamp(path);}
            finally{ShellIdentity.Notify(path,created);}
            return path;
        }
    }

    internal static class DesktopShortcuts {
        static readonly string[] LinkExtensions={".lnk",".url",".appref-ms"};

        internal static string[] Roots() {
            return new[]{
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
        }

        internal static bool IsLink(string path) {
            if(String.IsNullOrEmpty(path))return false;
            string ext=Path.GetExtension(path);
            foreach(string known in LinkExtensions)
                if(String.Equals(ext,known,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }

        internal static List<string> Scan(IEnumerable<string> directories,IEnumerable<string> pinned,out int unavailable){
            unavailable=0;
            var found=new List<string>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in pinned)seen.Add(Path.GetFullPath(path));
            foreach(string directory in directories){
                if(String.IsNullOrWhiteSpace(directory)){unavailable++;continue;}
                try{
                    foreach(string entry in Directory.EnumerateFiles(directory,"*",SearchOption.TopDirectoryOnly)){
                        if(!IsLink(entry))continue;
                        string full=Path.GetFullPath(entry);
                        if(seen.Add(full))found.Add(full);
                    }
                }catch(UnauthorizedAccessException){unavailable++;}
                 catch(IOException){unavailable++;}
                 catch(System.Security.SecurityException){unavailable++;}
            }
            found.Sort((a,b)=>{
                int r=String.Compare(Path.GetFileName(a),Path.GetFileName(b),StringComparison.OrdinalIgnoreCase);
                return r!=0?r:String.Compare(a,b,StringComparison.OrdinalIgnoreCase);
            });
            return found;
        }
    }
}
