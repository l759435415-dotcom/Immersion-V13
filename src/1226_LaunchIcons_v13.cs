using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Immersion {
    // Shell icon extraction runs in a dedicated STA. No thumbnails of target documents.
    internal sealed class LaunchIcons : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Size {public int x,y;}
        [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory {
            [PreserveSig] int GetImage(Size size,uint flags,out IntPtr bitmap);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out IImageFactory item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bmp);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path,uint attr,out ShellInfo info,uint size,uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct ShellInfo {
            public IntPtr handle;
            public int index;
            public uint attributes;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string type;
        }
        static BitmapSource Load(string path) {
            IntPtr bitmap=IntPtr.Zero;
            IImageFactory factory=null;
            try {
                var id=typeof(IImageFactory).GUID;
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out factory)==0 && factory!=null &&
                   factory.GetImage(new Size{x=64,y=64},5,out bitmap)==0 && bitmap!=IntPtr.Zero){
                    var result=Imaging.CreateBitmapSourceFromHBitmap(bitmap,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    result.Freeze();return result;
                }
            } catch(ExternalException) {
                // Some links provide only their legacy icon.
            } finally {
                if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
                if(factory!=null)Marshal.ReleaseComObject(factory);
            }
            ShellInfo info;
            SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(ShellInfo)),0x100);
            if(info.handle==IntPtr.Zero)return null;
            try{
                var source=Imaging.CreateBitmapSourceFromHIcon(info.handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();return source;
            }finally{DestroyIcon(info.handle);}
        }

        readonly Dictionary<string,BitmapSource> cache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        volatile int generation;
        volatile bool stopped;
        public void Show(Dictionary<string,Action<BitmapSource>> visible){
            int token=++generation;
            var pending=new List<KeyValuePair<string,Action<BitmapSource>>>();
            foreach(var pair in visible){
                BitmapSource icon;
                if(cache.TryGetValue(pair.Key,out icon))pair.Value(icon);
                else pending.Add(pair);
            }
            if(pending.Count==0)return;
            var thread=new Thread(new ThreadStart(delegate{
                foreach(var pair in pending){
                    if(stopped || token!=generation)return;
                    try{
                        var icon=Load(pair.Key);
                        if(icon==null || stopped || ui.HasShutdownStarted)continue;
                        ui.BeginInvoke(new Action(delegate{
                            if(stopped)return;
                            cache[pair.Key]=icon;
                            if(token==generation)pair.Value(icon);
                        }));
                    }catch(Exception){ /* keep the fallback badge */ }
                }
            }));
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground=true;thread.Start();
        }
        public void Dispose(){stopped=true;generation++;}
    }
}
