using System;
using System.Collections.Generic;
using System.IO;

namespace Immersion {
    internal static class HomeShortcut {
        // Only after the main window has actually been shown. Never touch the
        // user's desktop in the login helper, taskbar worker or offline tests.
        internal static void OnFirstShow(Main window,string folder){
            EventHandler ready=null;
            ready=delegate{
                if(!window.IsVisible)return;
                window.ContentRendered-=ready;
                System.Threading.Tasks.Task.Run(delegate{
                    try{
                        CreateOnce(folder,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                            System.Reflection.Assembly.GetExecutingAssembly().Location);
                    }catch(Exception){ /* Read-only folders or disabled shell automation: the app still runs. */ }
                });
            };
            window.ContentRendered+=ready;
        }
        internal static void CreateOnce(string folder,string desktop,string exe){
            var marker=Path.Combine(folder,"desktop-v13.txt");
            if(File.Exists(marker) || !Directory.Exists(desktop))return;
            Directory.CreateDirectory(folder);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            for(int i=0;i<100;i++){
                string name=i==0?"Immersion":i==1?"Immersion V13":"Immersion V13 ("+i+")";
                string path=Path.Combine(desktop,name+".lnk");
                if(File.Exists(path) || Directory.Exists(path))continue;
                dynamic shortcut=shell.CreateShortcut(path);
                shortcut.TargetPath=exe;
                shortcut.WorkingDirectory=Path.GetDirectoryName(exe);
                shortcut.IconLocation=exe+",0";
                shortcut.Description="Immersion V13";
                shortcut.Arguments="--home";
                if(File.Exists(path))continue;
                shortcut.Save();
                if(File.Exists(path))File.WriteAllText(marker,"1");
                return;
            }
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
