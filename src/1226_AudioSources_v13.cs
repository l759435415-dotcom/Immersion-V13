using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Immersion {
    // Core Audio fallback for programs without Windows media metadata.
    // Only inspect session state, process ID and a numeric peak, never sample audio.
    internal sealed class AudioSources {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices {
            void Endpoints(int flow,uint mask,out IEndpoints devices);
        }
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpoints {
            void Count(out uint count);
            void Item(uint index,out IDevice device);
        }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice {
            void Activate(ref Guid id,uint context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager {
            void Unused1();void Unused2();
            void Sessions(out ISessions sessions);
        }
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions {
            void Count(out int count);
            void Item(int index,out ISession session);
        }
        [ComImport,Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISession {void State(out int value);}
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISession2 {
            void State(out int value);
            void N1();void N2();void N3();void N4();void N5();void N6();void N7();void N8();void N9();void N10();
            void ProcessId(out uint value);
            [PreserveSig] int SystemSounds();
        }
        [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMeter {void Peak(out float value);}
        static void Release(object obj){if(obj!=null && Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
        string last="";
        DateTime lastSignal;
        internal int Inspected;
        public string Active(){
            uint process=0;
            float best=.00005f;
            IDevices devices=null;IEndpoints endpoints=null;
            Inspected=0;
            try{
                devices=(IDevices)new Devices();
                devices.Endpoints(0,1,out endpoints);
                uint n;endpoints.Count(out n);
                for(uint i=0;i<n;i++){
                    IDevice device=null;object instance=null;ISessions sessions=null;
                    try{
                        endpoints.Item(i,out device);
                        var iid=typeof(IManager).GUID;
                        device.Activate(ref iid,23,IntPtr.Zero,out instance);
                        ((IManager)instance).Sessions(out sessions);
                        int count;sessions.Count(out count);
                        for(int j=0;j<count;j++){
                            ISession session=null;
                            try{
                                sessions.Item(j,out session);
                                int state;session.State(out state);Inspected++;
                                if(state!=1)continue;
                                var details=(ISession2)session;
                                uint pid;details.ProcessId(out pid);
                                if(pid==0 || details.SystemSounds()==0)continue;
                                float level;((IMeter)session).Peak(out level);
                                if(level>best){process=pid;best=level;}
                            }catch(COMException){}catch(InvalidCastException){}
                            finally{Release(session);}
                        }
                    }catch(COMException){}
                    finally{Release(sessions);Release(instance);Release(device);}
                }
                if(process!=0){
                    using(var app=Process.GetProcessById((int)process))last=app.ProcessName;
                    lastSignal=DateTime.UtcNow;
                }
            }catch(Exception){}
            finally{Release(endpoints);Release(devices);}
            return (DateTime.UtcNow-lastSignal).TotalSeconds<3?last:"";
        }
    }
}