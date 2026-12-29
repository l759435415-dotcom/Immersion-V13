using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Accessibility;

namespace Immersion {
    // Receive button edges while the main window is in the background. Leave
    // normal mouse input (including Explorer's own double-click) untouched.
    internal sealed class DesktopIcons : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Device {
            internal ushort Page,Usage;internal uint Flags;internal IntPtr Target;
        }
        // Immersion is built for x64. RAWINPUTHEADER is 24 bytes there.
        [StructLayout(LayoutKind.Explicit,Size=48)] struct MousePacket {
            [FieldOffset(0)] internal uint Type;
            [FieldOffset(28)] internal ushort Buttons;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct Point {internal int X,Y;}
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref Device device,uint count,uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr raw,uint cmd,out MousePacket data,ref uint size,uint header);
        [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
        [DllImport("user32.dll")] static extern uint GetMessageTime();
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int n);
        [DllImport("user32.dll")] static extern bool GetPhysicalCursorPos(out Point p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Point p);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr last,string cls,string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IAccessible obj);
        HwndSource source;
        IntPtr host,view,list,hidden;
        IAccessible items;
        Point previous;
        uint lastTime;
        bool pending;
        internal bool Enabled {get{return source!=null;}}
        bool Locate(){
            foreach(string cls in new[]{"Progman","WorkerW"}){
                IntPtr root=IntPtr.Zero;
                while((root=FindWindowEx(IntPtr.Zero,root,cls,null))!=IntPtr.Zero){
                    var v=FindWindowEx(root,IntPtr.Zero,"SHELLDLL_DefView",null);
                    if(v==IntPtr.Zero)continue;
                    var l=FindWindowEx(v,IntPtr.Zero,"SysListView32",null);
                    if(l==IntPtr.Zero)continue;
                    if(list!=l){items=null;pending=false;hidden=IntPtr.Zero;}
                    host=root;view=v;list=l;return true;
                }
            }
            return false;
        }
        bool Blank(Point p){
            try{
                if(items==null){
                    Guid iid=typeof(IAccessible).GUID;
                    if(AccessibleObjectFromWindow(list,0xfffffffc,ref iid,out items)!=0 || items==null)return false;
                }
                // A list child is an icon or its label. Only CHILDID_SELF is empty.
                object hit=items.accHitTest(p.X,p.Y);
                return hit is int && (int)hit==0;
            }catch(COMException){items=null;return false;}
        }
        static bool Register(IntPtr handle){
            var d=new Device{Page=1,Usage=2,Flags=handle==IntPtr.Zero?1u:0x100u,Target=handle};
            return RegisterRawInputDevices(ref d,1,(uint)Marshal.SizeOf(typeof(Device)));
        }
        internal bool Enable(IntPtr handle){
            if(Enabled)return true;
            var hwnd=HwndSource.FromHwnd(handle);
            if(hwnd==null || !Locate())return false;
            // Warm the Explorer accessibility provider before the first gesture.
            Point p;if(GetPhysicalCursorPos(out p))Blank(p);
            if(!Register(handle))return false;
            source=hwnd;source.AddHook(Input);
            return true;
        }
        IntPtr Input(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
            if(msg!=0xff)return IntPtr.Zero;
            MousePacket m;uint size=48;Point p;
            if(GetRawInputData(lp,0x10000003,out m,ref size,24)!=48 || m.Type!=0)return IntPtr.Zero;
            if((m.Buttons&0x54)!=0)pending=false;
            if((m.Buttons&1)!=0 && GetPhysicalCursorPos(out p))Press(p,GetMessageTime());
            return IntPtr.Zero;
        }
        internal void Press(Point p,uint now){
            var target=WindowFromPhysicalPoint(p);
            bool pair=pending && unchecked(now-lastTime)<=GetDoubleClickTime() &&
                Math.Abs(p.X-previous.X)<=GetSystemMetrics(36)/2 &&
                Math.Abs(p.Y-previous.Y)<=GetSystemMetrics(37)/2;
            pending=false;
            // Ordinary app clicks never need a shell lookup. Refresh stale handles after Explorer restarts.
            if(target!=list && target!=host && target!=view && list!=IntPtr.Zero && IsWindow(list))return;
            if(!Locate())return;
            bool visible=IsWindowVisible(list);
            if(visible){
                if(target!=list || !Blank(p))return;
            }else if(hidden!=list || (target!=view && target!=host && target!=list))return;
            if(!pair){pending=true;previous=p;lastTime=now;return;}
            if(ShowWindowAsync(list,visible?0:8))hidden=visible?list:IntPtr.Zero;
        }
        public void Dispose(){
            if(source!=null){
                Register(IntPtr.Zero);
                if(!source.IsDisposed)source.RemoveHook(Input);
                source=null;
            }
            if(hidden!=IntPtr.Zero && Locate() && hidden==list)ShowWindowAsync(list,8);
            pending=false;hidden=IntPtr.Zero;items=null;
        }
    }
    internal partial class Main {
        readonly DesktopIcons icons=new DesktopIcons();
        void ToggleIcons(){
            if(testing)return;
            if(icons.Enabled)icons.Dispose();
            else if(!icons.Enable(new WindowInteropHelper(this).Handle)){
                Notify("无法连接桌面，请稍后重试。");return;
            }
            SaveLogin();Draw();
        }
    }
}
