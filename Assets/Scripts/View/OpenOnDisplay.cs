using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Moves the window to the monitor named by <c>--odyssey-display</c>, which Odyssey Desktop passes
/// with the connector name on Wayland and the GDI device name on Windows.
/// </summary>
public static class OpenOnDisplay
{
    private const string ArgumentName = "--odyssey-display";
    private const string PlayerWindowClass = "UnityWndClass";
    private const uint MonitorDefaultToNearest = 2;

    [RuntimeInitializeOnLoadMethod]
    private static async void Move()
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, ArgumentName);
        if (at < 0 || at + 1 >= args.Length) return;
        var wanted = args[at + 1];
        var displays = new List<DisplayInfo>();
        Screen.GetDisplayLayout(displays);

        if (Application.platform == RuntimePlatform.WindowsPlayer)
        {
            // Unity does not expose device names, so try each display and ask Windows where the window went.
            var window = PlayerWindow();
            if (window == IntPtr.Zero)
            {
                Debug.LogWarning($"Cannot open on display {wanted}: the window of the game was not found");
                return;
            }
            var home = Screen.mainWindowDisplayInfo;
            var seen = new List<string>();
            foreach (var display in displays)
            {
                await Screen.MoveMainWindowTo(display, Vector2Int.zero);
                var device = DeviceName(window);
                if (device == wanted)
                {
                    Debug.Log($"Opened on display {device}");
                    return;
                }
                seen.Add(device);
            }
            await Screen.MoveMainWindowTo(home, Vector2Int.zero);
            Debug.Log($"No display is named {wanted}, only {string.Join(", ", seen)}");
        }
        else
        {
            // SDL may append the size of the monitor to the connector name.
            int found = displays.FindIndex(d => d.name == wanted || d.name.StartsWith(wanted + " "));
            if (found < 0)
            {
                Debug.Log($"No display is named {wanted}, only {string.Join(", ", displays.Select(d => d.name))}");
                return;
            }
            await Screen.MoveMainWindowTo(displays[found], Vector2Int.zero);
            Debug.Log($"Opened on display {displays[found].name}");
        }
    }

    // By class and process, because the window need not be visible or focused yet.
    private static IntPtr PlayerWindow()
    {
        var window = IntPtr.Zero;
        while ((window = FindWindowExW(IntPtr.Zero, window, PlayerWindowClass, null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(window, out uint owner);
            if (owner == GetCurrentProcessId()) break;
        }
        return window;
    }

    private static string DeviceName(IntPtr window)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(MonitorFromWindow(window, MonitorDefaultToNearest), ref info) ? info.Device : null;
    }

    // MONITORINFOEXW. The two rectangles are not read.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public int MonitorLeft, MonitorTop, MonitorRight, MonitorBottom;
        public int WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [DllImport("kernel32")]
    private static extern uint GetCurrentProcessId();

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string windowClass, string title);

    [DllImport("user32")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
}
