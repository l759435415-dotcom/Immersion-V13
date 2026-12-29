using System;
using System.Runtime.InteropServices;

// Both the island and the control center can activate MMDeviceEnumerator
// concurrently. Two managed coclasses for this CLSID can cause a persistent
// InvalidCastException on first use. Share the types, not the COM instances.
namespace Immersion.AudioInterop {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class DeviceEnumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDevices {
        void Endpoints(int flow,uint mask,out IEndpoints devices);
        void Default(int flow,int role,out IDevice device);
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IEndpoints {
        void Count(out uint count);
        void Item(uint index,out IDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDevice {
        void Activate(ref Guid id,uint context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object instance);
        void Properties(int mode,out IProperties store);
    }
    [StructLayout(LayoutKind.Sequential)] internal struct PropertyKey {internal Guid Format;internal uint Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)] internal struct AudioPropertyValue {
        [FieldOffset(0)]internal ushort Type;
        [FieldOffset(8)]internal IntPtr Text;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IProperties {
        void Count();void At();
        void Get(ref PropertyKey key,out AudioPropertyValue value);
    }
}
