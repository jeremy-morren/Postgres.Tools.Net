using System.Net.Sockets;
#if NETCOREAPP2_2
using System.Runtime.InteropServices;
#endif

namespace Postgres.Tools.Net.Tests;

internal static class SocketHelpers
{
    /// <summary>
    /// Prevents child processes from inheriting the socket.
    /// </summary>
    /// <remarks>
    /// On Windows, .NET Core 2.2 creates sockets that are inherited by child processes.
    /// Afterwards, reading from the socket can fail with "The I/O operation has been aborted".
    /// .NET Core 3.1 and later don't create them like that, and .NET Framework isn't affected
    /// </remarks>
    public static void DisableInheritance(this Socket socket)
    {
#if NETCOREAPP2_2
        const int handleFlagInherit = 1;
        if (OperatingSystem.IsWindows() && !SetHandleInformation(socket.Handle, handleFlagInherit, 0))
            throw new InvalidOperationException($"SetHandleInformation failed with error {Marshal.GetLastWin32Error()}");
#endif
    }

#if NETCOREAPP2_2
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetHandleInformation(IntPtr handle, int mask, int flags);
#endif
}
