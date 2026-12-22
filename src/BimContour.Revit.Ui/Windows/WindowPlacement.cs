using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     Keeps a plugin window on the visible desktop. A modeless window can end up outside every
///     monitor in two ways: the user minimized it and a hide (closing the window, or the host hiding
///     all windows when the last document closes) kept the minimized state, or the native frame kept
///     the <c>-32000</c> minimized position while the WPF state read as
///     <see cref="Window.WindowState" /> <see cref="WindowState.Normal" />. Both leave a "shown"
///     window that renders nothing, so this helper checks the native frame, not the WPF state.
/// </summary>
internal static class WindowPlacement
{
    /// <summary>Width of the window frame that must stay visible to consider the window shown.</summary>
    private const int MinimumVisibleWidth = 64;

    /// <summary>Height of the frame (the title bar) that must stay visible to consider it shown.</summary>
    private const int MinimumVisibleHeight = 32;

    /// <summary>
    ///     Restores an iconified window and, when its native frame does not intersect the desktop
    ///     enough to be grabbed, moves it to the centre of the monitor that shows
    ///     <paramref name="referenceHandle" /> (the primary monitor when that handle is zero).
    ///     Best-effort: a failing native call never breaks showing the window.
    /// </summary>
    public static void EnsureOnScreen(Window window, IntPtr referenceHandle)
    {
        try
        {
            var windowHandle = new WindowInteropHelper(window).Handle;
            if (windowHandle == IntPtr.Zero) return;

            // A window hidden while minimized reopens iconified: restore it before judging the frame.
            if (NativeMethods.IsIconic(windowHandle))
                NativeMethods.ShowWindow(windowHandle, NativeMethods.ShowRestore);

            if (!NativeMethods.GetWindowRect(windowHandle, out var frame)) return;

            var desktop = DesktopBounds();
            var visibleWidth = Math.Min(frame.Right, desktop.Right) - Math.Max(frame.Left, desktop.Left);
            var visibleHeight = Math.Min(frame.Bottom, desktop.Bottom) - Math.Max(frame.Top, desktop.Top);
            if (visibleWidth >= MinimumVisibleWidth && visibleHeight >= MinimumVisibleHeight) return;

            var workArea = WorkArea(referenceHandle != IntPtr.Zero ? referenceHandle : windowHandle);
            var width = frame.Right - frame.Left;
            var height = frame.Bottom - frame.Top;
            var left = workArea.Left + Math.Max(0, (workArea.Right - workArea.Left - width) / 2);
            var top = workArea.Top + Math.Max(0, (workArea.Bottom - workArea.Top - height) / 2);

            NativeMethods.SetWindowPos(
                windowHandle,
                IntPtr.Zero,
                left,
                top,
                0,
                0,
                NativeMethods.NoSize | NativeMethods.NoZOrder | NativeMethods.NoActivate);
        }
        catch
        {
            // Placement is best-effort: the window must still show when the native calls fail.
        }
    }

    /// <summary>Bounds of all monitors together, in physical pixels.</summary>
    private static NativeMethods.NativeRect DesktopBounds()
    {
        var left = NativeMethods.GetSystemMetrics(NativeMethods.VirtualScreenX);
        var top = NativeMethods.GetSystemMetrics(NativeMethods.VirtualScreenY);
        return new NativeMethods.NativeRect
        {
            Left = left,
            Top = top,
            Right = left + NativeMethods.GetSystemMetrics(NativeMethods.VirtualScreenWidth),
            Bottom = top + NativeMethods.GetSystemMetrics(NativeMethods.VirtualScreenHeight)
        };
    }

    /// <summary>
    ///     The working area (without the taskbar) of the monitor that shows
    ///     <paramref name="referenceHandle" />. Falls back to the primary monitor, then to the whole
    ///     desktop, so a stale handle still yields a usable rectangle.
    /// </summary>
    private static NativeMethods.NativeRect WorkArea(IntPtr referenceHandle)
    {
        var monitor = NativeMethods.MonitorFromWindow(referenceHandle, NativeMethods.MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
            monitor = NativeMethods.MonitorFromWindow(IntPtr.Zero, NativeMethods.MonitorDefaultToPrimary);

        var info = new NativeMethods.MonitorInfo { Size = Marshal.SizeOf(typeof(NativeMethods.MonitorInfo)) };
        return monitor != IntPtr.Zero && NativeMethods.GetMonitorInfo(monitor, ref info)
            ? info.WorkArea
            : DesktopBounds();
    }

    private static class NativeMethods
    {
        public const int ShowRestore = 9;
        public const int NoSize = 0x0001;
        public const int NoZOrder = 0x0004;
        public const int NoActivate = 0x0010;

        public const int MonitorDefaultToPrimary = 1;
        public const int MonitorDefaultToNearest = 2;

        public const int VirtualScreenX = 76;
        public const int VirtualScreenY = 77;
        public const int VirtualScreenWidth = 78;
        public const int VirtualScreenHeight = 79;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr windowHandle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr windowHandle, int command);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr windowHandle, out NativeRect rectangle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(
            IntPtr windowHandle,
            IntPtr insertAfter,
            int x,
            int y,
            int width,
            int height,
            int flags);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr windowHandle, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetMonitorInfo(IntPtr monitorHandle, ref MonitorInfo info);

        [StructLayout(LayoutKind.Sequential)]
        public struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect WorkArea;
            public int Flags;
        }
    }
}
