using System;
using System.Runtime.InteropServices;

namespace Immersion {
    // Render the shell's foreground on a non-interactive layer. Only the taskbar
    // gets printed. Its pixels stay in memory and are never saved or transmitted.
    internal static partial class TaskbarSession {
        [StructLayout(LayoutKind.Sequential)] struct BitmapInfo {
            internal uint Size;internal int Width,Height;
            internal ushort Planes,Bits;
            internal uint Compression,Bytes;
            internal int X,Y;internal uint Used,Important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {
            internal byte Op,Flags,Opacity,AlphaFormat;
        }
        [StructLayout(LayoutKind.Sequential)] struct Message {
            public IntPtr Window;public uint Id;public UIntPtr W;public IntPtr L;
            public uint Time;public Cursor Point;public uint Private;
        }
        [DllImport("user32.dll")] static extern bool PeekMessage(out Message m,IntPtr h,uint min,uint max,uint remove);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Message msg);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr target,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,IntPtr owner,IntPtr menu,IntPtr module,IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref Cursor point,ref Cursor size,IntPtr source,ref Cursor origin,uint key,ref Blend blend,uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo bmi,uint usage,out IntPtr data,IntPtr section,uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr value);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();

        static void Pump(){
            Message m;
            while(PeekMessage(out m,IntPtr.Zero,0,0,1))DispatchMessage(ref m);
        }
        // PrintWindow's full-content render omits the desktop, leaving a nearly
        // uniform material with a small amount of noise. Detect light/dark per frame.
        internal static bool Foreground(int[] pixels,int w,int h,int[] counts){
            Array.Clear(counts,0,counts.Length);
            int count=0;
            for(int i=0;i<pixels.Length;i+=4){
                int c=pixels[i],r=(c>>16)&255,g=(c>>8)&255,b=c&255;
                if(Math.Abs(g-b)<6 && Math.Abs(r-g)<6){counts[g]++;count++;}
            }
            int shade=0;
            for(int j=1;j<256;j++)if(counts[j]>counts[shade])shade=j;
            if(count<pixels.Length/16 || counts[shade]<pixels.Length/350)return false;
            int solid=0;
            for(int y=0,k=0;y<h;y++){
                bool rim=h<w && (y<2 || y>=h-1);
                for(int x=0;x<w;x++,k++){
                    int c=pixels[k],r=(c>>16)&255,g=(c>>8)&255,b=c&255;
                    int delta=Math.Max(Math.Abs(r-shade),Math.Max(Math.Abs(g-shade),Math.Abs(b-shade)));
                    if(delta<=6 || rim || (w<h && (x<2 || x==w-1))){pixels[k]=0;continue;}
                    if(delta>=35){
                        pixels[k]=c|unchecked((int)0xff000000);solid++;continue;
                    }
                    // Suppress residual grain, keep antialiased edges premultiplied.
                    int a=(delta-6)*255/29;
                    int white=(shade*(255-a)+127)/255;
                    pixels[k]=(a<<24)|(Math.Min(a,Math.Max(0,r-white))<<16)|
                        (Math.Min(a,Math.Max(0,g-white))<<8)|Math.Min(a,Math.Max(0,b-white));
                }
            }
            return solid>=10 && solid<pixels.Length*3/4;
        }
        sealed class Glass : IDisposable {
            readonly IntPtr source;
            IntPtr window,dc,bmp,bits,old;
            int width,height,lastLeft,lastTop;
            int[] pixels;
            readonly int[] counts=new int[256];
            long refreshAt;
            long retryUntil;
            internal Glass(IntPtr h){source=h;}
            void ReleaseSurface(){
                if(old!=IntPtr.Zero)SelectObject(dc,old);
                if(bmp!=IntPtr.Zero)DeleteObject(bmp);
                if(dc!=IntPtr.Zero)DeleteDC(dc);
                old=bmp=dc=bits=IntPtr.Zero;pixels=null;
            }
            bool Allocate(int w,int h){
                if(w==width && h==height && pixels!=null)return true;
                ReleaseSurface();
                if(w<1 || h<1 || (long)w*h>5000000)return false;
                dc=CreateCompatibleDC(IntPtr.Zero);
                var info=new BitmapInfo{Size=40,Width=w,Height=-h,Planes=1,Bits=32};
                bmp=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
                if(bmp==IntPtr.Zero || dc==IntPtr.Zero)return false;
                old=SelectObject(dc,bmp);
                if(old==IntPtr.Zero)return false;
                pixels=new int[w*h];width=w;height=h;
                return true;
            }
            internal void Hide(){
                if(window!=IntPtr.Zero && IsWindowVisible(window))ShowWindow(window,0);
                refreshAt=retryUntil=0;
            }
            bool RetryFrame(){
                // A newly revealed XAML taskbar can briefly return a blank frame.
                // Keep the native window transparent while its icons become ready.
                long now=clock.ElapsedMilliseconds;
                if(retryUntil==0)retryUntil=now+600;
                return now<retryUntil;
            }
            // A hidden layered window retains its last composited foreground.
            // Reveal it before PrintWindow can block on Explorer's animation.
            internal void ShowReady(Area r){
                if(window==IntPtr.Zero || r.Right-r.Left!=width || r.Bottom-r.Top!=height)return;
                IntPtr previous=GetWindow(source,3);
                uint flags=0x0051; // SHOWWINDOW | NOACTIVATE | NOSIZE
                if(previous==window)flags|=4;
                if(previous==IntPtr.Zero)previous=new IntPtr(-1);
                if(!SetWindowPos(window,previous,r.Left,r.Top,0,0,flags))return;
                lastLeft=r.Left;lastTop=r.Top;
                refreshAt=clock.ElapsedMilliseconds+16;
            }
            internal bool Draw(bool prime=false){
                if(!IsWindowVisible(source)){Hide();return true;}
                Area r;
                if(!GetWindowRect(source,out r))return false;
                // Skip capture only when the previous frame still has the correct position and stacking.
                if(clock.ElapsedMilliseconds<refreshAt && r.Left==lastLeft && r.Top==lastTop &&
                    r.Right-r.Left==width && r.Bottom-r.Top==height && GetWindow(source,3)==window)return true;
                if(!Allocate(r.Right-r.Left,r.Bottom-r.Top) || IsHungAppWindow(source))return false;
                if(!PrintWindow(source,dc,2))return RetryFrame();
                GdiFlush();
                Marshal.Copy(bits,pixels,0,pixels.Length);
                if(!Foreground(pixels,width,height,counts))return RetryFrame();
                retryUntil=0;
                // PrintWindow may have waited for an entire native slide.
                Area current;
                if(!GetWindowRect(source,out current) || current.Right-current.Left!=width ||
                    current.Bottom-current.Top!=height)return true;
                r=current;
                Marshal.Copy(pixels,0,bits,pixels.Length);
                if(window==IntPtr.Zero){
                    // WS_EX_NOACTIVATE | TOOLWINDOW | LAYERED | TRANSPARENT
                    window=CreateWindowEx(0x080800a0,"STATIC","Immersion.TaskbarGlass",0x80000000,0,0,1,1,
                        IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                    if(window==IntPtr.Zero)return false;
                }
                var to=new Cursor{X=r.Left,Y=r.Top};var size=new Cursor{X=width,Y=height};
                var zero=new Cursor();var blend=new Blend{Opacity=255,AlphaFormat=1};
                if(!UpdateLayeredWindow(window,IntPtr.Zero,ref to,ref size,dc,ref zero,0,ref blend,2))return false;
                lastLeft=r.Left;lastTop=r.Top;
                if(prime)return true;
                // Follow the native taskbar's stacking order instead of covering menus.
                IntPtr previous=GetWindow(source,3);
                if(previous!=window){
                    if(previous==IntPtr.Zero)previous=new IntPtr(-1);
                    if(!SetWindowPos(window,previous,0,0,0,0,0x0053))return false;
                }else if(!IsWindowVisible(window))ShowWindow(window,8);
                Cursor p;
                bool hover=GetCursorPos(out p) && p.X>=r.Left && p.X<r.Right && p.Y>=r.Top && p.Y<r.Bottom;
                refreshAt=clock.ElapsedMilliseconds+(hover?32:140);
                return true;
            }
            public void Dispose(){
                if(window!=IntPtr.Zero)DestroyWindow(window);
                window=IntPtr.Zero;ReleaseSurface();
            }
        }
    }
}
