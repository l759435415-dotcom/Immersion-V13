using System;
using Immersion.AudioInterop;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace Immersion {
    internal sealed class PanelState {
        internal int Volume=-1,Brightness=-1,Battery=-1;
        internal bool? Muted;
        // A missing friendly name does not mean the output device disappeared.
        internal string Speaker,Monitor="显示设置";
        internal string WifiName;
        internal bool? WifiConnected;
        internal readonly bool?[] Enabled=new bool?[4];
    }

    internal static class ControlDevices {
        // Keep Core Audio endpoint objects local to a single worker operation.
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref AudioPropertyValue v);
        [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume {
            void Register();void Unregister();void Channels();void SetDb();
            void SetScalar(float amount,ref Guid source);
            void GetDb();void GetScalar(out float amount);
            void SetChannelDb();void SetChannel();void GetChannelDb();void GetChannel();
            void SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,ref Guid source);
            void GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
        }
        static void Release(object o){if(o!=null && Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
        static readonly object audioGate=new object();
        internal static void Audio(PanelState state,int? amount=null,bool? mute=null){
            // Slider writes and refreshes may share a COM endpoint wrapper.
            lock(audioGate){AccessAudio(state,amount,mute);}
        }
        static void AccessAudio(PanelState state,int? amount,bool? mute){
            IDevices devices=null;IDevice device=null;IProperties store=null;object raw=null;
            try{
                devices=(IDevices)new DeviceEnumerator();
                devices.Default(0,1,out device);
                var id=typeof(IVolume).GUID;device.Activate(ref id,23,IntPtr.Zero,out raw);
                var level=(IVolume)raw;
                var origin=Guid.Empty;
                if(amount.HasValue)level.SetScalar(Math.Max(0,Math.Min(100,amount.Value))/100f,ref origin);
                if(mute.HasValue)level.SetMute(mute.Value,ref origin);
                if(state==null)return;
                float scalar;level.GetScalar(out scalar);
                state.Volume=(int)Math.Round(scalar*100);
                // A missing mute flag must not invalidate the level or skip the device name.
                try{bool muted;level.GetMute(out muted);state.Muted=muted;}
                catch(COMException){}
                device.Properties(0,out store);
                var key=new PropertyKey{Format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Id=14};
                AudioPropertyValue value;store.Get(ref key,out value);
                try{if(value.Type==31 && value.Text!=IntPtr.Zero)state.Speaker=Marshal.PtrToStringUni(value.Text);}
                finally{PropVariantClear(ref value);}
            }finally{Release(store);Release(raw);Release(device);Release(devices);}
        }
        static volatile string internalPanel;
        static volatile string panelName;
        internal static void Light(PanelState state,int? amount=null){
            // Select one active backlight. Do not write to every display when several are attached.
            string type=amount.HasValue?"WmiMonitorBrightnessMethods":"WmiMonitorBrightness";
            string panel=internalPanel;
            if(amount.HasValue && String.IsNullOrEmpty(panel))throw new InvalidOperationException();
            using(var query=new ManagementObjectSearcher(@"root\wmi","SELECT * FROM "+type+" WHERE Active=True"))
            using(var rows=query.Get()){
                foreach(ManagementObject item in rows)using(item){
                    string key=(string)item["InstanceName"];
                    if(amount.HasValue){
                        if(!String.Equals(key,panel,StringComparison.OrdinalIgnoreCase))continue;
                        var result=item.InvokeMethod("WmiSetBrightness",new object[]{(uint)0,(byte)Math.Max(0,Math.Min(amount.Value,100))});
                        if(Convert.ToUInt32(result)!=0)throw new InvalidOperationException();
                        return;
                    }
                    state.Brightness=Convert.ToInt32(item["CurrentBrightness"]);
                    if(internalPanel!=key){panelName=null;internalPanel=key;}
                    panel=key;break;
                }
            }
            if(amount.HasValue)throw new InvalidOperationException();
            if(state.Brightness<0){internalPanel=null;panelName=null;panel=null;}
            if(panelName==null){
                using(var query=new ManagementObjectSearcher(@"root\wmi","SELECT * FROM WmiMonitorID WHERE Active=True"))
                using(var rows=query.Get()){
                    foreach(ManagementObject item in rows)using(item){
                        if(panel!=null && !String.Equals(panel,(string)item["InstanceName"],StringComparison.OrdinalIgnoreCase))continue;
                        var chars=item["UserFriendlyName"] as ushort[];
                        if(chars!=null)panelName=new string(chars.TakeWhile(c=>c!=0).Select(c=>(char)c).ToArray()).Trim();
                        break;
                    }
                }
            }
            if(!String.IsNullOrWhiteSpace(panelName))state.Monitor=panelName;
        }
        [StructLayout(LayoutKind.Sequential)] struct Power {
            public byte AC,Flags,Percent,Status;
            public uint Remaining,Full;
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power state);
        static async Task<T> Result<T>(IAsyncOperation<T> op,int timeout){
            try{
                for(int i=0;op.Status==AsyncStatus.Started;i++){
                    if(i*25>=timeout){op.Cancel();throw new TimeoutException();}
                    await Task.Delay(25);
                }
                return op.GetResults();
            }finally{if(op.Status!=AsyncStatus.Started)op.Close();}
        }
        static NetworkOperatorTetheringManager Hotspot(){
            var p=NetworkInformation.GetInternetConnectionProfile();
            if(p==null)return null;
            return NetworkOperatorTetheringManager.CreateFromConnectionProfile(p);
        }
        static bool IsConnectedWifi(ConnectionProfile profile){
            return profile!=null && profile.IsWlanConnectionProfile &&
                profile.GetNetworkConnectivityLevel()!=NetworkConnectivityLevel.None;
        }
        static void ReadWifi(PanelState state){
            // The Internet route may be Ethernet or a VPN. Ignore saved, disconnected profiles.
            var profile=NetworkInformation.GetInternetConnectionProfile();
            if(!IsConnectedWifi(profile))
                profile=NetworkInformation.GetConnectionProfiles().FirstOrDefault(IsConnectedWifi);
            state.WifiConnected=profile!=null;
            if(profile==null)return;
            var name=profile.WlanConnectionProfileDetails.GetConnectedSsid();
            if(!String.IsNullOrWhiteSpace(name))
                state.WifiName=name.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
        }
        internal static PanelState Levels(int index=-1){
            var state=new PanelState();
            if(index!=1){
                try{Audio(state);}catch(Exception){
                    // A disappearing endpoint can be replaced between Default and Activate.
                    // Retry reads only; never replay a user write on a different device.
                    if(state.Volume<0)try{Audio(state);}catch(Exception){}
                }
            }
            if(index!=0)try{Light(state);}catch(Exception){}
            return state;
        }
        internal static async Task<PanelState> Read(){
            var state=new PanelState();
            Power battery;
            if(GetSystemPowerStatus(out battery) && battery.Percent<=100 && (battery.Flags&128)==0)state.Battery=battery.Percent;
            // Read only. Windows owns the airplane-mode setting.
            try{
                var flight=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState","",null);
                if(flight is int && ((int)flight==0 || (int)flight==1))state.Enabled[3]=(int)flight==1;
            }catch(Exception){}
            try{
                var radios=await Result(Radio.GetRadiosAsync(),1800);
                for(int i=0;i<2;i++){
                    var kind=i==0?RadioKind.WiFi:RadioKind.Bluetooth;
                    var r=radios.FirstOrDefault(x=>x.Kind==kind);
                    if(r!=null && (r.State==RadioState.On || r.State==RadioState.Off))state.Enabled[i]=r.State==RadioState.On;
                }
            }catch(Exception){}
            if(state.Enabled[0]!=false)try{ReadWifi(state);}catch(Exception){/* Keep radio state usable if the name is unavailable. */}
            try{
                var hotspot=Hotspot();
                if(hotspot!=null){
                    var value=hotspot.TetheringOperationalState;
                    if(value==TetheringOperationalState.On || value==TetheringOperationalState.Off)
                        state.Enabled[2]=value==TetheringOperationalState.On;
                }
            }catch(Exception){}
            return state;
        }
        internal static async Task<bool> ChangeRadio(int index,bool on,Func<bool> active){
            // Request consent only for a user click on the UI thread.
            if(index!=0 && index!=1)return false;
            if(await Result(Radio.RequestAccessAsync(),30000)!=RadioAccessStatus.Allowed || !active())return false;
            var radios=await Result(Radio.GetRadiosAsync(),2200);
            var kind=index==0?RadioKind.WiFi:RadioKind.Bluetooth;
            var r=radios.FirstOrDefault(item=>item.Kind==kind);
            if(r==null || !active())return false;
            var wanted=on?RadioState.On:RadioState.Off;
            if(r.State==wanted)return true;
            if(await Result(r.SetStateAsync(wanted),5000)!=RadioAccessStatus.Allowed)return false;
            for(int n=0;n<30 && active() && r.State!=wanted;n++)await Task.Delay(100);
            return r.State==wanted;
        }
        internal static async Task<bool> ChangeHotspot(bool on){
            var hotspot=Hotspot();if(hotspot==null)return false;
            var result=await Result(on?hotspot.StartTetheringAsync():hotspot.StopTetheringAsync(),15000);
            return result.Status==TetheringOperationStatus.Success;
        }
    }
}
