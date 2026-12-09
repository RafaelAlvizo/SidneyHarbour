using UnityEngine;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
#endif

namespace SidneyHarbor.Game
{
    internal sealed class SidDisplayMode
    {
        internal static bool IsFullscreen => Screen.fullScreenMode == FullScreenMode.FullScreenWindow
            || Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen;

        Vector2Int windowSize = new Vector2Int(1280, 720);
        int requestFrame = -1;
        bool lastFullscreen;

        internal void Initialize(bool explicitLaunchMode)
        {
            lastFullscreen = IsFullscreen;
            if (explicitLaunchMode) SidSave.Settings.fullscreen = lastFullscreen;
            else if (SidSave.Settings.fullscreen || lastFullscreen) Switch(SidSave.Settings.fullscreen);
            else RestoreWindow();
        }

        internal void Switch(bool fullscreen)
        {
            var display = Screen.mainWindowDisplayInfo;
            if (fullscreen)
            {
                if (!IsFullscreen && requestFrame < 0)
                {
                    windowSize = new Vector2Int(Screen.width, Screen.height);
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                    placement = ReadPlacement(Window());
#endif
                }
                Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
            }
            else
            {
                var work = display.workArea;
                int width = Mathf.Clamp(windowSize.x, 1, Mathf.Max(1, work.width - 16));
                int height = Mathf.Clamp(windowSize.y, 1, Mathf.Max(1, work.height - 48));
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
            }
            requestFrame = Time.frameCount;
        }

        internal void Update()
        {
            // SetResolution takes effect after the frame. Only restore the Windows placement after Unity restores the frame.
            if (requestFrame == Time.frameCount) return;
            bool fullscreen = IsFullscreen;
            if (requestFrame >= 0)
            {
                if (fullscreen != SidSave.Settings.fullscreen && Time.frameCount - requestFrame < 30) return;
                requestFrame = -1;
                if (!fullscreen) RestoreWindow();
            }
            else if (fullscreen == lastFullscreen) return;
            else if (fullscreen)
            {
                // Alt+Enter can reuse the window's render size. Fill the monitor just as the Graphics option does.
                var d = Screen.mainWindowDisplayInfo;
                if (Screen.width != d.width || Screen.height != d.height) Switch(true);
            }
            else RestoreWindow();
            lastFullscreen = fullscreen;
            if (SidSave.Settings.fullscreen == fullscreen) return;
            SidSave.Settings.fullscreen = fullscreen;
            SidSettingsScreen.Current?.DisplayModeChanged();
        }

        void RestoreWindow()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            var hwnd = Window();
            var normal = placement ?? ReadPlacement(hwnd);
            bool restore = placement.HasValue;
            placement = null;
            if (!normal.HasValue) return;
            var p = normal.Value;
            var monitor = new MonitorInfo { size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfoW(MonitorFromWindow(hwnd, 2), ref monitor)) return;

            // WINDOWPLACEMENT uses workspace coordinates. Keep the title bar reachable, including after a monitor change.
            var r = p.normal;
            int workWidth = monitor.work.right - monitor.work.left, workHeight = monitor.work.bottom - monitor.work.top;
            int width = Math.Min(r.right - r.left, workWidth), height = Math.Min(r.bottom - r.top, workHeight);
            if (width <= 0 || height <= 0) return;
            int x = Mathf.Clamp(r.left, monitor.bounds.left, monitor.bounds.left + workWidth - width);
            int y = Mathf.Clamp(r.top, monitor.bounds.top, monitor.bounds.top + workHeight - height);
            if (!restore && r.left == x && r.top == y && r.right == x + width && r.bottom == y + height) return;
            p.normal = new Bounds { left = x, top = y, right = x + width, bottom = y + height };
            SetWindowPlacement(hwnd, ref p);
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // Unity owns the native window style and swap chain. Windows owns the restored position and maximized state.
        [StructLayout(LayoutKind.Sequential)] struct Bounds { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Placement
        {
            public int size, flags, show, minX, minY, maxX, maxY;
            public Bounds normal;
        }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int size; public Bounds bounds, work; public int flags; }
        Placement? placement;

        static IntPtr Window()
        {
            uint self = GetCurrentProcessId();
            IntPtr hwnd = IntPtr.Zero;
            while ((hwnd = FindWindowExW(IntPtr.Zero, hwnd, "UnityWndClass", null)) != IntPtr.Zero)
            {
                GetWindowThreadProcessId(hwnd, out uint owner);
                if (owner == self) break;
            }
            return hwnd;
        }

        static Placement? ReadPlacement(IntPtr hwnd)
        {
            var p = new Placement { size = Marshal.SizeOf(typeof(Placement)) };
            if (hwnd != IntPtr.Zero && GetWindowPlacement(hwnd, ref p)) return p;
            return null;
        }

        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string windowClass, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", ExactSpelling = true)] static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
#endif
    }
}
