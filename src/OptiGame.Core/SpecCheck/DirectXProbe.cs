using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace OptiGame.Core.SpecCheck;

public sealed record DirectXAdapter(string Name, bool Software, int? DirectX);

/// <summary>
/// Asks Direct3D which feature levels each graphics adapter supports. Port of Game Spec Check's dx.py. No window
/// and no lasting device: the create calls are made without an output device, which only tests support.
/// </summary>
public static partial class DirectXProbe
{
    static readonly Lazy<IReadOnlyList<DirectXAdapter>> Cached = new(Query);

    /// <summary>Asked once per run. Empty when Direct3D cannot be asked.</summary>
    public static IReadOnlyList<DirectXAdapter> Adapters() => Cached.Value;

    /// <summary>The DirectX version a game can use, from the highest Direct3D 12 and 11 feature levels.</summary>
    public static int? Version(int? d3d12, int? d3d11) =>
        d3d12 >= 0xB000 ? 12 : d3d11 >= 0xB000 ? 11 : d3d11 >= 0xA000 ? 10 : d3d11 >= 0x9100 ? 9 : null;

    /// <summary>The tested version for the card with this name. Null when no real adapter matches it.</summary>
    public static int? Pick(IReadOnlyList<DirectXAdapter> adapters, string gpuName)
    {
        static string Plain(string s) => Spaces().Replace(Marks().Replace(s.ToLowerInvariant(), ""), " ").Trim();
        var wanted = Plain(gpuName);
        if (wanted.Length == 0) return null;
        return adapters.FirstOrDefault(a => !a.Software && Plain(a.Name) == wanted)?.DirectX;
    }

    [GeneratedRegex(@"\((r|tm)\)")] private static partial Regex Marks();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    // ------------------------------------------------------------------ asking

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct AdapterDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1(IntPtr self, uint index, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1(IntPtr self, out AdapterDesc desc);

    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);
    [DllImport("d3d12.dll")] static extern int D3D12CreateDevice(IntPtr adapter, int minimumLevel, ref Guid riid, IntPtr device);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
        int[] levels, uint count, uint sdkVersion, IntPtr device, out int level, IntPtr context);

    static T Method<T>(IntPtr com, int index) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(com), index * IntPtr.Size));

    static IReadOnlyList<DirectXAdapter> Query()
    {
        var found = new List<DirectXAdapter>();
        var factory = IntPtr.Zero;
        try
        {
            var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            if (CreateDXGIFactory1(ref factoryId, out factory) < 0) return found;
            var next = Method<EnumAdapters1>(factory, 12);
            for (uint i = 0; i < 16; i++)
            {
                if (next(factory, i, out var adapter) < 0) break;
                try
                {
                    if (Method<GetDesc1>(adapter, 10)(adapter, out var desc) < 0) continue;
                    found.Add(new(desc.Description.Trim(), (desc.Flags & 2) != 0, Version(Level12(adapter), Level11(adapter))));
                }
                finally { Marshal.Release(adapter); }
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
        return found;
    }

    static int? Level12(IntPtr adapter)
    {
        try
        {
            var deviceId = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");
            return D3D12CreateDevice(adapter, 0xB000, ref deviceId, IntPtr.Zero) >= 0 ? 0xB000 : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    static int? Level11(IntPtr adapter)
    {
        int[] levels = { 0xB100, 0xB000, 0xA100, 0xA000, 0x9300, 0x9200, 0x9100 };
        // Runtimes without 11_1 reject the whole list, so it is tried again without it.
        foreach (var list in new[] { levels, levels[1..] })
            if (D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0, list, (uint)list.Length, 7, IntPtr.Zero, out var level, IntPtr.Zero) >= 0)
                return level;
        return null;
    }
}
