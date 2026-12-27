using System;
using System.Runtime.InteropServices;

namespace Immersion {
    internal static partial class TaskbarSession {
        [StructLayout(LayoutKind.Sequential)] struct Message {
            public IntPtr Window;public uint Id;public UIntPtr W;public IntPtr L;
            public uint Time;public Cursor Point;public uint Private;
        }
        [DllImport("user32.dll")] static extern bool PeekMessage(out Message m,IntPtr h,uint min,uint max,uint remove);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Message msg);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);

        static void Pump(){
            Message m;
            while(PeekMessage(out m,IntPtr.Zero,0,0,1))DispatchMessage(ref m);
        }
    }
}
