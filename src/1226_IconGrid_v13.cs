using System;
using System.Runtime.InteropServices;

namespace Immersion {
    // Let Explorer expand its own desktop view, including label hitboxes.
    // Never rewrite item coordinates, spacing, sort order or alignment flags.
    internal sealed class IconGrid : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct AppBarData {
            internal int Size;
            internal IntPtr Window;
            internal uint Callback,Edge;
            internal int Left,Top,Right,Bottom;
            internal IntPtr State;
        }
        [DllImport("shell32.dll")]static extern UIntPtr SHAppBarMessage(uint message,ref AppBarData data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
        const uint GetState=4,SetState=10;
        const int AutoHide=1;
        bool changed;
        internal static int Desired(int state,bool hidden){
            return hidden?state|AutoHide:state&~AutoHide;
        }
        internal bool Enable(){
            var data=new AppBarData{Size=Marshal.SizeOf(typeof(AppBarData)),Window=FindWindow("Shell_TrayWnd",null)};
            if(data.Window==IntPtr.Zero)return false;
            int current=(int)SHAppBarMessage(GetState,ref data).ToUInt64();
            if((current&AutoHide)!=0)return true;
            data.State=new IntPtr(Desired(current,true));
            changed=true;
            SHAppBarMessage(SetState,ref data);
            return (SHAppBarMessage(GetState,ref data).ToUInt64()&AutoHide)!=0;
        }
        public void Dispose(){
            if(!changed)return;
            var data=new AppBarData{Size=Marshal.SizeOf(typeof(AppBarData)),Window=FindWindow("Shell_TrayWnd",null)};
            if(data.Window==IntPtr.Zero)return;
            int current=(int)SHAppBarMessage(GetState,ref data).ToUInt64();
            if((current&AutoHide)!=0){
                data.State=new IntPtr(Desired(current,false));
                SHAppBarMessage(SetState,ref data);
            }
            changed=false;
        }
    }
}
