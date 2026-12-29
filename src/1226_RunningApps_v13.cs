using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Immersion {
    internal sealed class LiveApp {
        internal string Key,Name;
        internal IntPtr Window;
        internal uint Pid;
        internal BitmapSource Icon;
    }

    internal static class RunningApps {
        delegate bool Visit(IntPtr h,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visit visit,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int slot);
        [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr h,int slot);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder cls,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int size);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint ms,out IntPtr result);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr handle,uint flags,StringBuilder s,ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        static string ProgramPath(uint pid){
            IntPtr proc=OpenProcess(0x1000,false,pid);
            if(proc==IntPtr.Zero)return "";
            try{
                int len=1024;
                var name=new StringBuilder(len);
                return QueryFullProcessImageName(proc,0,name,ref len)?name.ToString():"";
            }finally{CloseHandle(proc);}
        }
        internal static List<LiveApp> List(IntPtr dock,ISet<IntPtr> testOnly=null){
            var result=new List<LiveApp>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths=new Dictionary<uint,string>();
            EnumWindows(delegate(IntPtr h,IntPtr unused){
                if(h==dock || (testOnly!=null && !testOnly.Contains(h)))return true;
                if(!IsWindowVisible(h))return true;
                int ex=GetWindowLong(h,-20);
                if((ex&0x80)!=0 || (ex&0x8000000)!=0)return true;
                if((ex&0x40000)==0 && GetWindow(h,4)!=IntPtr.Zero)return true;
                int hidden;
                if(DwmGetWindowAttribute(h,14,out hidden,4)==0 && hidden!=0)return true;
                var cls=new StringBuilder(128);GetClassName(h,cls,cls.Capacity);
                string name=cls.ToString();
                if(name=="Progman" || name=="WorkerW" || name=="Shell_TrayWnd" ||
                   name=="Shell_SecondaryTrayWnd" || name=="Windows.UI.Core.CoreWindow" || name=="#32768")return true;
                var title=new StringBuilder(320);
                if(GetWindowText(h,title,title.Capacity)==0 || String.IsNullOrWhiteSpace(title.ToString()))return true;
                uint pid;GetWindowThreadProcessId(h,out pid);if(pid==0)return true;
                string path;
                if(!paths.TryGetValue(pid,out path)){path=ProgramPath(pid);paths.Add(pid,path);}
                string key=String.IsNullOrEmpty(path)?"pid:"+pid:path;
                // ApplicationFrameHost serves multiple independent packaged apps.
                if(name=="ApplicationFrameWindow")key="frame:"+h;
                if(!seen.Add(key))return true;
                result.Add(new LiveApp{Key=key,Window=h,Name=title.ToString(),Pid=pid});
                return true;
            },IntPtr.Zero);
            return result;
        }

        internal static BitmapSource ReadIcon(IntPtr h){
            // WM_GETICON and class icons are shared handles, never destroy them.
            IntPtr handle;
            SendMessageTimeout(h,0x7f,new IntPtr(1),IntPtr.Zero,2,55,out handle);
            if(handle==IntPtr.Zero)handle=GetClassLongPtr(h,-14);
            if(handle==IntPtr.Zero)handle=GetClassLongPtr(h,-34);
            if(handle==IntPtr.Zero)return null;
            try{
                var bmp=Imaging.CreateBitmapSourceFromHIcon(handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                bmp.Freeze();return bmp;
            }catch(Exception){return null;}
        }
        internal static bool Activate(LiveApp app){
            uint pid;GetWindowThreadProcessId(app.Window,out pid);
            if(pid!=app.Pid || !IsWindowVisible(app.Window))return false;
            if(IsIconic(app.Window))ShowWindowAsync(app.Window,9);
            return SetForegroundWindow(app.Window);
        }
        internal static List<LiveApp> Stable(List<LiveApp> old,List<LiveApp> current){
            var fresh=current.ToDictionary(a=>a.Key,StringComparer.OrdinalIgnoreCase);
            var ordered=new List<LiveApp>();
            foreach(var before in old){
                LiveApp now;
                if(!fresh.TryGetValue(before.Key,out now))continue;
                if(before.Window==now.Window && before.Pid==now.Pid && now.Icon==null)now.Icon=before.Icon;
                ordered.Add(now);fresh.Remove(before.Key);
            }
            ordered.AddRange(current.Where(x=>fresh.ContainsKey(x.Key)));
            return ordered;
        }
    }
}
