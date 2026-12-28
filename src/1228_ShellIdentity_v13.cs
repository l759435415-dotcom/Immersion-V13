using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Immersion {
    internal static class ShellIdentity {
        internal const string Id="Immersion.Desktop.Windows";
        const string Resource="Immersion.Desktop.ico";
        static Key appId=new Key{Format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Index=5};
        [StructLayout(LayoutKind.Sequential,Pack=4)]
        struct Key {internal Guid Format;internal uint Index;}
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct Value {
            [FieldOffset(0)]internal ushort Type;
            [FieldOffset(8)]internal IntPtr Text;
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Store {
            void GetCount(out uint count);
            void GetAt(uint index,out Key key);
            void GetValue(ref Key key,out Value value);
            void SetValue(ref Key key,ref Value value);
            void Commit();
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string id);
        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHGetPropertyStoreForWindow(IntPtr handle,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out Store store);
        [DllImport("ole32.dll")]static extern int PropVariantClear(ref Value value);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern void SHChangeNotify(int change,uint flags,string path,IntPtr unused);

        internal static void Start(){
            // This must run before WPF, including launches from a packaged development host.
            SetCurrentProcessExplicitAppUserModelID(Id);
        }
        static void SetId(Store store){
            var value=new Value{Type=31,Text=Marshal.StringToCoTaskMemUni(Id)};
            try{store.SetValue(ref appId,ref value);}
            finally{PropVariantClear(ref value);}
        }
        internal static void Bind(Window window){
            using(var stream=typeof(ShellIdentity).Assembly.GetManifestResourceStream(Resource)){
                if(stream!=null)window.Icon=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            }
            window.SourceInitialized+=delegate{
                var iid=typeof(Store).GUID;
                Store store;
                if(SHGetPropertyStoreForWindow(new WindowInteropHelper(window).Handle,ref iid,out store)<0)return;
                try{SetId(store);}
                catch(COMException){ /* The process ID still applies if a window rejects properties. */ }
                finally{Marshal.ReleaseComObject(store);}
            };
        }

        // A stable, content-specific icon source avoids reusing Explorer's old EXE icon.
        internal static string IconPath(string exe){
            try{
                byte[] bytes;
                using(var input=typeof(ShellIdentity).Assembly.GetManifestResourceStream(Resource))
                using(var data=new MemoryStream()){
                    if(input==null)return exe;
                    input.CopyTo(data);bytes=data.ToArray();
                }
                string dir=Path.Combine(Path.GetDirectoryName(exe),"ImmersionData");
                Directory.CreateDirectory(dir);
                string token;
                using(var hash=System.Security.Cryptography.SHA256.Create())
                    token=BitConverter.ToString(hash.ComputeHash(bytes),0,6).Replace("-","");
                for(int i=0;i<8;i++){
                    string path=Path.Combine(dir,"Immersion-"+token+(i==0?"":"-"+i)+".ico");
                    if(File.Exists(path)){
                        if(new FileInfo(path).Length==bytes.Length && bytes.SequenceEqual(File.ReadAllBytes(path)))return path;
                        continue;
                    }
                    using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        output.Write(bytes,0,bytes.Length);
                    Notify(path,true);
                    return path;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return exe;
        }
        internal static void Stamp(string path){
            object link=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"),true));
            try{
                var file=(IPersistFile)link;
                file.Load(path,2);
                var store=(Store)link;
                Value old;
                store.GetValue(ref appId,out old);
                try{if(old.Type==31 && Marshal.PtrToStringUni(old.Text)==Id)return;}
                finally{PropVariantClear(ref old);}
                SetId(store);
                store.Commit();
                file.Save(path,true);
            }finally{Marshal.ReleaseComObject(link);}
        }
        internal static void Notify(string path,bool created){
            // SHCNF_PATHW | SHCNF_FLUSHNOWAIT, only for this item, never reset the global cache.
            SHChangeNotify(created?2:0x2000,0x2005,path,IntPtr.Zero);
        }
    }
}
