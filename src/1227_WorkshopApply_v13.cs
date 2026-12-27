using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Immersion {
    internal static partial class SteamWallpaper {
        internal static Scene NativeScene(WorkshopItem item){
            var path=item.VideoPath??item.ImagePath;
            if(path==null || !File.Exists(path) ||
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return null;
            return new Scene{Origin=item,Title=item.Title,FileName=path,Video=item.VideoPath!=null,Category=item.Type};
        }
        internal static Scene RestoreMedia(string path){
            try{
                if(String.IsNullOrEmpty(path) || !Path.IsPathRooted(path))return null;
                var folder=Path.GetDirectoryName(path);
                var id=Path.GetFileName(folder);
                foreach(var root in Libraries(Roots())){
                    var expected=Path.Combine(root,"steamapps","workshop","content",AppId,id);
                    if(!String.Equals(folder,expected,StringComparison.OrdinalIgnoreCase))continue;
                    var item=ReadProject(folder);
                    if(item!=null && (item.VideoPath==path || item.ImagePath==path))return NativeScene(item);
                }
            }catch(Exception){}
            return null;
        }
    }

    internal sealed partial class DesktopEngine {
        internal static string DesktopCommand(string project){
            if(String.IsNullOrEmpty(project) || !Path.IsPathRooted(project) ||
                !String.Equals(Path.GetFileName(project),"project.json",StringComparison.OrdinalIgnoreCase) ||
                project.IndexOfAny(new[]{'"','\r','\n'})>=0 || !File.Exists(project) ||
                (File.GetAttributes(project)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidOperationException("壁纸项目已不可用，请检查 Steam 下载。");
            return "openWallpaper -file \""+project+"\" -monitor 0";
        }
        internal static async Task<bool> ApplyDesktop(string project,Func<bool> cancelled){
            var command=DesktopCommand(project);
            var target=new DesktopEngine();
            target.executable=await Task.Run(()=>Locate(out target.pid));
            if(cancelled())return false;
            if(target.executable==null){
                var folder=await Task.Run(()=>SteamWallpaper.Installation(SteamWallpaper.Roots()));
                if(folder==null || cancelled())return false;
                var exe=Path.Combine(folder,"wallpaper64.exe");
                if(!File.Exists(exe))exe=Path.Combine(folder,"wallpaper32.exe");
                if(!File.Exists(exe) || (File.GetAttributes(exe)&FileAttributes.ReparsePoint)!=0)return false;
                using(var p=Process.Start(new ProcessStartInfo(exe){
                    WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true
                })){
                    if(p==null)return false;
                }
                for(int i=0;i<50 && !cancelled();i++){
                    await Task.Delay(240);
                    target.executable=await Task.Run(()=>Locate(out target.pid));
                    if(target.executable!=null){
                        await Task.Delay(850);
                        break;
                    }
                }
            }
            if(cancelled() || target.executable==null)return false;
            return await Task.Run(()=>target.Send(command));
        }
    }

    internal partial class Main {
        bool ApplyingNative(WorkshopItem item){
            if(item.Local!=null && item.Local.Id!=0)return applied==item.Local;
            return applied!=null && applied.FileName!=null &&
                (applied.FileName==item.VideoPath || applied.FileName==item.ImagePath ||
                (item.Local!=null && applied.FileName==item.Local.FileName));
        }
        Button WorkshopAction(WorkshopItem item,TextBlock status){

            string caption=ApplyingNative(item)?"停止壁纸":"设为桌面壁纸";
            Button button=null;
            button=UI.Btn(caption,delegate{ApplyWorkshop(item,button,status);},true,138);
            button.Height=34;
            button.ToolTip=item.EngineProject==null?"使用本机原文件":"使用 Wallpaper Engine 在主屏显示";
            UI.Space(button,0,0,12);
            return button;
        }
        async void ApplyWorkshop(WorkshopItem item,Button button,TextBlock status){
            var overlay=workshopOverlay;
            if(overlay==null || !button.IsEnabled || (item.Local==null && !workshop.Contains(item)))return;
            button.IsEnabled=false;
            try{
                if(ApplyingNative(item)){
                    StopWallpaper();button.Content="设为桌面壁纸";return;
                }
                var scene=item.Local??SteamWallpaper.NativeScene(item);
                if(scene!=null){
                    Apply(scene);
                    if(applied!=scene)throw new InvalidOperationException();
                    if(scene.Video){
                        button.Content="正在应用…";
                        if(!await desktop.VideoReady || applied!=scene)throw new InvalidOperationException();
                    }
                }else if(item.EngineProject!=null){
                    button.Content="正在应用…";
                    bool sent=await DesktopEngine.ApplyDesktop(item.EngineProject,()=>closing || workshopOverlay!=overlay);
                    if(!sent)throw new InvalidOperationException();
                    if(!closing && workshopOverlay==overlay){
                        StopWallpaper();RememberEngineHome(item);Save();
                    }
                }else throw new InvalidOperationException();
                // A slow video or engine response must never close a newer preview.
                if(!closing && workshopOverlay==overlay)DismissWorkshop();
            }catch(Exception){
                if(workshopOverlay==overlay){
                    button.Content="设为桌面壁纸";
                    if(fullTile!=null)fullTile.Status=null;
                    status.Text=item.EngineProject==null?"应用失败，请检查本地原文件":"应用失败，请检查壁纸引擎和下载状态";
                }
            }finally{button.IsEnabled=true;}
        }
    }
}
