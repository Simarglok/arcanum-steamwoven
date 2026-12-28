using Arcanum.Presentation;

namespace Arcanum.TerrainViewer;

/// <summary>This process's real command line, with the options the engine consumed and does not report; empty when the system does not give it. (ARC-DEV-3479)</summary>
internal static class LauncherProcessArguments
{
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "sysctl", SetLastError = true)]
    private static extern int SysctlSize(int[] name, uint namelen, IntPtr oldp, ref nuint oldlenp, IntPtr newp, nuint newlen);

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "sysctl", SetLastError = true)]
    private static extern int SysctlRead(int[] name, uint namelen, byte[] oldp, ref nuint oldlenp, IntPtr newp, nuint newlen);

    public static string[] Mac()
    {
        try
        {
            int[] mib = [1, 49, System.Environment.ProcessId];
            nuint size = 0;
            if (SysctlSize(mib, 3, IntPtr.Zero, ref size, IntPtr.Zero, 0) != 0 || size == 0 || size > 1 << 20) return [];
            var buffer = new byte[size];
            if (SysctlRead(mib, 3, buffer, ref size, IntPtr.Zero, 0) != 0) return [];
            return RenderThreadRestart.ParseProcArgs(buffer[..(int)size]);
        }
        catch (Exception) { return []; }
    }
}
