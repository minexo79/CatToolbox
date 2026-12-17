using System.Runtime.InteropServices;
using System.Text;

namespace CatToolBox.Riserbot.Mac;

/// <summary>Entry points into libSystem (Mach host_statistics, host_page_size, sysctlbyname). Constants match mach/*.h.</summary>
internal static class Mach
{
    private const string Lib = "libSystem.dylib";
    public const int HostCpuLoadInfo = 3; // HOST_CPU_LOAD_INFO
    public const int HostVmInfo64 = 4;    // HOST_VM_INFO64

    [StructLayout(LayoutKind.Sequential)]
    public struct CpuLoadInfo { public uint User, System, Idle, Nice; }

    /// <summary>vm_statistics64_data_t from mach/vm_statistics.h (Darwin 25 SDK; purges is a u64 before the two u32 counters).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct VmStatistics64
    {
        public uint FreeCount, ActiveCount, InactiveCount, WireCount;
        public ulong ZeroFillCount, Reactivations, Pageins, Pageouts, Faults, CowFaults, Lookups, Hits, Purges;
        public uint PurgeableCount, SpeculativeCount;
        public ulong Decompressions, Compressions, Swapins, Swapouts;
        public uint CompressorPageCount, ThrottledCount, ExternalPageCount, InternalPageCount;
        public ulong TotalUncompressedPagesInCompressor, SwappedCount;
    }

    [DllImport(Lib, EntryPoint = "mach_host_self")] public static extern uint HostSelf();
    [DllImport(Lib)] public static extern int host_page_size(uint host, out nuint pageSize);
    [DllImport(Lib)] public static extern int host_statistics(uint host, int flavor, out CpuLoadInfo info, ref uint count);
    [DllImport(Lib)] public static extern int host_statistics64(uint host, int flavor, out VmStatistics64 info, ref uint count);
    [DllImport(Lib)] public static extern int sysctlbyname(string name, IntPtr oldp, ref nuint oldlenp, IntPtr newp, nuint newlen);

    /// <summary>A sysctl string value; null when the name is absent.</summary>
    public static string? SysctlString(string name)
    {
        nuint len = 0;
        if (sysctlbyname(name, IntPtr.Zero, ref len, IntPtr.Zero, 0) != 0 || len == 0)
            return null;
        var buf = Marshal.AllocHGlobal((int)len);
        try
        {
            return sysctlbyname(name, buf, ref len, IntPtr.Zero, 0) == 0 ? Marshal.PtrToStringUTF8(buf) : null;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    /// <summary>A sysctl u64 value (e.g. hw.memsize); 0 when the name is absent or short.</summary>
    public static ulong SysctlU64(string name)
    {
        nuint len = 8;
        var buf = Marshal.AllocHGlobal(8);
        try
        {
            return sysctlbyname(name, buf, ref len, IntPtr.Zero, 0) == 0 && len == 8 ? (ulong)Marshal.ReadInt64(buf) : 0;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }
}

/// <summary>CoreFoundation helpers: CFString creation/reading, CFDictionary lookups, CFNumber and CFURL.</summary>
internal static class Cf
{
    private const string Lib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8 = 0x08000100;   // kCFStringEncodingUTF8
    private const int NumberDouble = 13;    // kCFNumberDoubleType

    [DllImport(Lib)] private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, IntPtr cStr, uint encoding);
    [DllImport(Lib)] private static extern nint CFStringGetLength(IntPtr str);
    [DllImport(Lib)] private static extern nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);
    [DllImport(Lib)] private static extern bool CFStringGetCString(IntPtr str, IntPtr buffer, nint bufferSize, uint encoding);
    [DllImport(Lib)] private static extern IntPtr CFDictionaryGetValue(IntPtr dict, IntPtr key);
    [DllImport(Lib)] private static extern bool CFNumberGetValue(IntPtr number, int type, out double value);
    [DllImport(Lib)] private static extern nint CFGetTypeID(IntPtr cf);
    [DllImport(Lib)] private static extern nint CFNumberGetTypeID();
    [DllImport(Lib)] private static extern nint CFStringGetTypeID();
    [DllImport(Lib)] private static extern nint CFDataGetTypeID();
    [DllImport(Lib)] private static extern nint CFDataGetLength(IntPtr data);
    [DllImport(Lib)] private static extern IntPtr CFDataGetBytePtr(IntPtr data);
    [DllImport(Lib)] private static extern IntPtr CFURLCreateWithString(IntPtr allocator, IntPtr urlString, IntPtr baseUrl);
    [DllImport(Lib)] public static extern void CFRelease(IntPtr cf);

    /// <summary>A retained CFString for s; caller releases. Zero on allocation failure.</summary>
    public static IntPtr String(string s)
    {
        var p = Marshal.StringToCoTaskMemUTF8(s);
        try { return CFStringCreateWithCString(IntPtr.Zero, p, Utf8); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>The UTF-8 text of a CFString; null when cf is zero or conversion fails.</summary>
    public static string? ToText(IntPtr cf)
    {
        if (cf == IntPtr.Zero)
            return null;
        var max = CFStringGetMaximumSizeForEncoding(CFStringGetLength(cf), Utf8) + 1;
        var buf = Marshal.AllocHGlobal((int)max);
        try
        {
            return CFStringGetCString(cf, buf, max, Utf8) ? Marshal.PtrToStringUTF8(buf) : null;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    /// <summary>dict[key]; zero when dict is zero or the key is absent.</summary>
    public static IntPtr DictValue(IntPtr dict, string key)
    {
        if (dict == IntPtr.Zero)
            return IntPtr.Zero;
        var k = String(key);
        try { return CFDictionaryGetValue(dict, k); }
        finally { CFRelease(k); }
    }

    /// <summary>A CFNumber as double; null when cf is not a number.</summary>
    public static double? Number(IntPtr cf)
    {
        return cf != IntPtr.Zero && CFGetTypeID(cf) == CFNumberGetTypeID() && CFNumberGetValue(cf, NumberDouble, out var v) ? v : null;
    }

    /// <summary>Text of a CFString or of a CFData holding a UTF-8/ASCII string; null otherwise.</summary>
    public static string? AnyText(IntPtr cf)
    {
        if (cf == IntPtr.Zero)
            return null;
        var type = CFGetTypeID(cf);
        if (type == CFStringGetTypeID())
            return ToText(cf);
        if (type == CFDataGetTypeID())
        {
            var len = (int)CFDataGetLength(cf);
            var ptr = CFDataGetBytePtr(cf);
            if (len > 0 && ptr != IntPtr.Zero)
            {
                var bytes = new byte[len];
                Marshal.Copy(ptr, bytes, 0, len);
                return Encoding.UTF8.GetString(bytes).TrimEnd('\0');
            }
        }
        return null;
    }

    /// <summary>A retained CFURL for a URI text; caller releases. Zero when the text is not a URL.</summary>
    public static IntPtr Url(string s)
    {
        var str = String(s);
        try { return str == IntPtr.Zero ? IntPtr.Zero : CFURLCreateWithString(IntPtr.Zero, str, IntPtr.Zero); }
        finally { if (str != IntPtr.Zero) CFRelease(str); }
    }
}

/// <summary>IOKit service matching and registry properties (the GPU accelerator's PerformanceStatistics).</summary>
internal static class IoKit
{
    private const string Lib = "/System/Library/Frameworks/IOKit.framework/IOKit";

    [DllImport(Lib)] public static extern IntPtr IOServiceMatching(IntPtr name); // name is const char *
    [DllImport(Lib)] public static extern int IOServiceGetMatchingServices(uint mainPort, IntPtr matching, out IntPtr existing);
    [DllImport(Lib)] public static extern IntPtr IOIteratorNext(IntPtr iterator);
    [DllImport(Lib)] public static extern int IOObjectRelease(IntPtr obj);
    [DllImport(Lib)] public static extern int IORegistryEntryCreateCFProperties(IntPtr entry, out IntPtr properties, IntPtr allocator, uint options);
}

/// <summary>LaunchServices: which app owns a URI scheme.</summary>
internal static class LaunchServices
{
    private const string Lib = "/System/Library/Frameworks/CoreServices.framework/CoreServices";

    /// <summary>Retained CFURL of the app registered for a URL; zero when no handler. kLSRolesAll covers every role.</summary>
    [DllImport(Lib)] public static extern IntPtr LSCopyDefaultApplicationURLForURL(IntPtr url, uint rolesMask, out IntPtr error);
}

/// <summary>SystemConfiguration: the user-facing computer name.</summary>
internal static class SysConfig
{
    private const string Lib = "/System/Library/Frameworks/SystemConfiguration.framework/SystemConfiguration";

    [DllImport(Lib)] public static extern IntPtr SCDynamicStoreCopyComputerName(IntPtr store, IntPtr encoding); // retained CFString
}

/// <summary>CoreAudio device properties; selectors and scopes are their FourCC integers from CoreAudio/AudioHardware.h.</summary>
internal static class CoreAudio
{
    private const string Lib = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";

    public const uint SystemObject = 1;                       // kAudioObjectSystemObject
    public const uint DefaultOutputDevice = 0x644F7574;       // kAudioHardwarePropertyDefaultOutputDevice 'dOut'
    public const uint DefaultInputDevice = 0x64496E20;        // kAudioHardwarePropertyDefaultInputDevice  'dIn '
    public const uint VolumeScalar = 0x766F6C6D;              // kAudioDevicePropertyVolumeScalar        'volm'
    public const uint Mute = 0x6D757465;                      // kAudioDevicePropertyMute                'mute'
    public const uint ScopeGlobal = 0x676C6F62;               // kAudioObjectPropertyScopeGlobal         'glob'
    public const uint ScopeOutput = 0x6F757470;               // kAudioObjectPropertyScopeOutput         'outp'
    public const uint ScopeInput = 0x696E7074;                // kAudioObjectPropertyScopeInput          'inpt'
    public const uint ElementMain = 0;                        // kAudioObjectPropertyElementMain

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyAddress { public uint Selector, Scope, Element; }

    [DllImport(Lib)] public static extern bool AudioObjectHasProperty(uint objectId, ref PropertyAddress address);
    [DllImport(Lib, EntryPoint = "AudioObjectGetPropertyData")] public static extern int GetU32(uint objectId, ref PropertyAddress address, uint qualifierSize, IntPtr qualifier, ref uint dataSize, out uint data);
    [DllImport(Lib, EntryPoint = "AudioObjectGetPropertyData")] public static extern int GetF32(uint objectId, ref PropertyAddress address, uint qualifierSize, IntPtr qualifier, ref uint dataSize, out float data);
    [DllImport(Lib, EntryPoint = "AudioObjectSetPropertyData")] public static extern int SetU32(uint objectId, ref PropertyAddress address, uint qualifierSize, IntPtr qualifier, uint dataSize, ref uint data);
    [DllImport(Lib, EntryPoint = "AudioObjectSetPropertyData")] public static extern int SetF32(uint objectId, ref PropertyAddress address, uint qualifierSize, IntPtr qualifier, uint dataSize, ref float data);
}
