using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace SharpCoreAgent.Desktop;

/// <summary>
/// Asks the desktop to get the developer's attention when a turn finishes while the window is not focused.
/// </summary>
/// <remarks>
/// There is no portable "notify me" in the BCL and no dependency is added for it, so this is the honest version per
/// OS: Windows flashes the taskbar button through <c>FlashWindowEx</c> (the shell's own attention request, no toast
/// registration and no AUMID), and every other OS returns false so the caller can fall back to the window title and
/// the tray tooltip, which work everywhere. A no-op that reports itself is better than a P/Invoke that pretends to
/// work on a platform nobody ran.
/// </remarks>
internal static class Attention
{
    private const uint FlashAll = 0x00000003;
    private const uint FlashTimerNoForeground = 0x0000000C;

    /// <summary>Flashes the window's taskbar button on Windows.</summary>
    /// <param name="window">The window to point at; nothing happens without a platform handle.</param>
    /// <returns><c>true</c> when the OS was asked, <c>false</c> when this platform has no such gesture here.</returns>
    public static bool Request(Window window)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Handle = handle,
            Flags = FlashAll | FlashTimerNoForeground,
            Count = 3,
            Timeout = 0,
        };

        return FlashWindowEx(ref info);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Handle;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }
}
