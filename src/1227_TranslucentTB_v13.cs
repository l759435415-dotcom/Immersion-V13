using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Immersion {
    // Scope activation and normal exit to the official Store package for this user.
    internal static class TranslucentTB {
        const string Family="28017CharlesMilette.TranslucentTB_v826wp6bftszj";
        const string AppId=Family+"!TranslucentTB";
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetPackagesByPackageFamily(string family,ref uint count,IntPtr names,ref uint length,IntPtr buffer);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetPackageFamilyName(IntPtr process,ref uint size,StringBuilder family);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);

        [ComImport,Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
        class ActivationManager {}
        [ComImport,Guid("2e941141-7f97-4756-ba1d-9decde894a3d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActivationManager {
            [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)]string id,
                [MarshalAs(UnmanagedType.LPWStr)]string arguments,uint options,out uint pid);
        }
        internal const string Product="9PF4KZ2VN4W9";
        static Version PackageVersion(string name){
            if(String.IsNullOrEmpty(name))return null;
            var parts=name.Split('_');
            Version version;
            if(parts.Length!=5 || parts[0]+"_"+parts[4]!=Family ||
                (parts[2]!="x64" && parts[2]!="arm64" && parts[2]!="neutral") ||
                (parts[3]!="" && parts[3]!="~") ||
                !Version.TryParse(parts[1],out version) || version.Revision<0)return null;
            return version;
        }
        internal static Version LocalVersion(){
            uint count=0,length=0;
            if(GetPackagesByPackageFamily(Family,ref count,IntPtr.Zero,ref length,IntPtr.Zero)!=122 ||
                count==0 || count>1024 || length==0 || length>1048576)return null;
            IntPtr block=Marshal.AllocHGlobal(checked((int)(count*IntPtr.Size+length*2)));
            try{
                IntPtr text=IntPtr.Add(block,(int)count*IntPtr.Size);
                if(GetPackagesByPackageFamily(Family,ref count,block,ref length,text)!=0)return null;
                Version latest=null;
                for(int i=0;i<count;i++){
                    var v=PackageVersion(Marshal.PtrToStringUni(Marshal.ReadIntPtr(block,i*IntPtr.Size)));
                    if(v!=null && (latest==null || v>latest))latest=v;
                }
                return latest;
            }finally{Marshal.FreeHGlobal(block);}
        }
        // Microsoft Store catalog metadata is advisory. The Store handles
        // eligibility and all installs. Do not interpret missing data as current.
        class Catalog {public Listing Product{get;set;}}
        class Listing {public string ProductId{get;set;} public Offer[] DisplaySkuAvailabilities{get;set;}}
        class Offer {public Item Sku{get;set;}}
        class Item {public Details Properties{get;set;}}
        class Details {public Package[] Packages{get;set;}}
        class Package {public string PackageFullName{get;set;} public string[] Architectures{get;set;}}
        internal static Version CatalogVersion(string json){
            var result=new JavaScriptSerializer().Deserialize<Catalog>(json);
            if(result==null || result.Product==null || result.Product.ProductId!=Product ||
                result.Product.DisplaySkuAvailabilities==null)return null;
            Version latest=null;
            foreach(var offer in result.Product.DisplaySkuAvailabilities){
                if(offer==null || offer.Sku==null || offer.Sku.Properties==null ||
                    offer.Sku.Properties.Packages==null)continue;
                foreach(var package in offer.Sku.Properties.Packages){
                    if(package==null || package.Architectures==null ||
                        Array.IndexOf(package.Architectures,"x64")<0)continue;
                    var v=PackageVersion(package.PackageFullName);
                    if(v!=null && (latest==null || v>latest))latest=v;
                }
            }
            return latest;
        }
        internal static Version CheckStore(System.Threading.CancellationToken token){
            try{
                string market=RegionInfo.CurrentRegion.TwoLetterISORegionName;
                if(market.Length!=2)return null;
                string url="https://displaycatalog.mp.microsoft.com/v7.0/products/"+
                    Product+"?market="+Uri.EscapeDataString(market)+"&languages=zh-cn&deviceFamily=Windows.Desktop";
                using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,
                    SslProtocols=System.Security.Authentication.SslProtocols.Tls12})
                using(var client=new HttpClient(handler)){
                    client.Timeout=TimeSpan.FromSeconds(10);
                    client.MaxResponseContentBufferSize=1048576;
                    using(var response=client.GetAsync(url,token).GetAwaiter().GetResult()){
                        if(!response.IsSuccessStatusCode)return null;
                        return CatalogVersion(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                    }
                }
            }catch(HttpRequestException){return null;}
            catch(OperationCanceledException){return null;}
            catch(IOException){return null;}
            catch(ArgumentException){return null;}
            catch(InvalidOperationException){return null;}
        }
        // Retry only rejected requests while Explorer and the Store get ready.
        // Once accepted, wait for the worker instead of sending a second request.
        internal static async Task<bool> RestoreAsync(Func<bool> wanted,Func<bool> shellReady,
            Func<bool> running,Func<Task<bool>> activate,Func<int,Task> delay){
            int nextAttempt=0;
            for(int tick=0;tick<75 && wanted();tick++){
                if(running())return true;
                if(tick>=nextAttempt && shellReady()){
                    if(await activate())return running();
                    nextAttempt=tick+10;
                }
                await delay(200);
            }
            return wanted() && running();
        }
        // An accepted request can precede TTB_WorkerWindow by several seconds.
        // Callers check the actual worker again before saving or painting state.
        internal static async Task<bool> RequestAsync(bool enable){
            try{
                if(!await Task.Run(()=>enable?Start():RequestExit()))return false;
                for(int n=0;n<60 && TaskbarSession.ExternalBackground!=enable;n++)
                    await Task.Delay(150);
                return true;
            }catch(COMException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
        internal static bool Start(){
            if(TaskbarSession.ExternalBackground)return true;
            if(LocalVersion()==null)return false;
            var manager=(IActivationManager)new ActivationManager();
            try{
                uint pid;
                return manager.ActivateApplication(AppId,null,0,out pid)>=0;
            }finally{Marshal.ReleaseComObject(manager);}
        }
        internal static bool RequestExit(){
            // WM_CLOSE on the tray window runs TranslucentTB's own shutdown
            // and restoration. Do not terminate a process or close unrelated trays.
            IntPtr worker=FindWindowEx(IntPtr.Zero,IntPtr.Zero,"TTB_WorkerWindow",null);
            if(worker==IntPtr.Zero)return true;
            uint pid;
            if(GetWindowThreadProcessId(worker,out pid)==0)return false;
            IntPtr process=OpenProcess(0x1000,false,pid);
            if(process==IntPtr.Zero)return false;
            try{
                uint size=128;
                var family=new StringBuilder((int)size);
                if(GetPackageFamilyName(process,ref size,family)!=0 || family.ToString()!=Family)return false;
                IntPtr tray=IntPtr.Zero;
                while((tray=FindWindowEx(IntPtr.Zero,tray,"TrayWindow","TranslucentTB"))!=IntPtr.Zero){
                    uint owner;
                    if(GetWindowThreadProcessId(tray,out owner)!=0 && owner==pid)
                        return PostMessage(tray,0x0010,IntPtr.Zero,IntPtr.Zero);
                }
                return false;
            }finally{CloseHandle(process);}
        }
    }
}
