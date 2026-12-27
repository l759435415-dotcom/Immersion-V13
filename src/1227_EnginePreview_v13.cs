using System;
using System.Diagnostics;
using System.IO;

namespace Immersion {
    // Only the explicit desktop action may send a command to Wallpaper Engine.
    internal sealed partial class DesktopEngine {
        string executable;
        int pid;
        static string Locate(out int pid){
            pid=0;
            string root=SteamWallpaper.Installation(SteamWallpaper.Roots());
            if(root==null)return null;
            foreach(string exe in new[]{"wallpaper64","wallpaper32"}){
                var path=Path.Combine(root,exe+".exe");
                foreach(var p in Process.GetProcessesByName(exe))using(p){
                    try{
                        if(String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase)){
                            pid=p.Id;return path;
                        }
                    }catch(Exception){}
                }
            }
            return null;
        }
        bool Send(string command){
            if(executable==null)return false;
            try{
                using(var running=Process.GetProcessById(pid)){
                    if(!String.Equals(running.MainModule.FileName,executable,StringComparison.OrdinalIgnoreCase))return false;
                }
                using(var p=Process.Start(new ProcessStartInfo(executable,"-control "+command){
                    WorkingDirectory=Path.GetDirectoryName(executable),UseShellExecute=false,CreateNoWindow=true
                }))return p!=null && p.WaitForExit(4500) && p.ExitCode==0;
            }catch(Exception){return false;}
        }
    }
}
