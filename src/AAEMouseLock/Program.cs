using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

[assembly: AssemblyTitle("AAE Smart Mouse Lock")]
[assembly: AssemblyDescription("PID-scoped smart mouse lock: only clips cursor during active gameplay (hidden cursor)")]
[assembly: AssemblyCompany("Abdullah Asim Ersin")]
[assembly: AssemblyProduct("AAE Launcher")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Abdullah Asim Ersin. MIT License.")]
[assembly: AssemblyVersion("5.2.0.0")]
[assembly: AssemblyFileVersion("5.2.0.0")]

public static class SmartMouseLock {
    private const uint CURSOR_SHOWING = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO {
        public int cbSize;
        public uint flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
    [DllImport("user32.dll")] private static extern bool ClipCursor(ref RECT lpRect);
    [DllImport("user32.dll")] private static extern bool ClipCursor(IntPtr lpRect);
    [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CURSORINFO pci);

    private static bool IsCursorHidden() {
        CURSORINFO ci = new CURSORINFO();
        ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
        if (!GetCursorInfo(ref ci)) return false;
        return (ci.flags & CURSOR_SHOWING) == 0;
    }

    public static void Main(string[] args) {
        int targetPid = -1;
        for (int i = 0; i < args.Length - 1; i++) {
            if (args[i] == "--pid") int.TryParse(args[i + 1], out targetPid);
        }
        if (targetPid <= 0) return;

        Process proc = null;
        try { proc = Process.GetProcessById(targetPid); }
        catch { return; }

        bool isClipped = false;
        try {
            while (!proc.HasExited) {
                IntPtr fg = GetForegroundWindow();
                uint fgPid = 0;
                if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);

                // SMART LOCK: Clip ONLY when our exact game PID is foreground AND cursor is HIDDEN (in-game crosshair).
                // When menu/inventory/title-bar/fullscreen button is active, cursor is visible -> ALWAYS FREE!
                if (fg != IntPtr.Zero && fgPid == (uint)targetPid && IsCursorHidden()) {
                    RECT rc;
                    if (GetClientRect(fg, out rc) && (rc.Right - rc.Left) > 120 && (rc.Bottom - rc.Top) > 120) {
                        POINT tl = new POINT { X = rc.Left, Y = rc.Top };
                        POINT br = new POINT { X = rc.Right, Y = rc.Bottom };
                        ClientToScreen(fg, ref tl);
                        ClientToScreen(fg, ref br);
                        RECT clip = new RECT {
                            Left = tl.X + 4,
                            Top = tl.Y + 4,
                            Right = br.X - 4,
                            Bottom = br.Y - 4
                        };
                        ClipCursor(ref clip);
                        isClipped = true;
                    }
                } else if (isClipped) {
                    ClipCursor(IntPtr.Zero);
                    isClipped = false;
                }

                Thread.Sleep(80);
            }
        } finally {
            ClipCursor(IntPtr.Zero);
        }
    }
}
