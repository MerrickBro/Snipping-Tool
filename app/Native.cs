// --== WINDOWS CALLS ==--
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SnippingTool
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
        delegate bool EnumProc(IntPtr h, IntPtr l);
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(int a, int b, bool on);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint m, uint a, IntPtr s);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr x);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Rect r, int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint f, IntPtr t, out IntPtr p);

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string s);

        public static readonly uint SnipMessage = RegisterWindowMessage("MerrickBro.Snipping-Tool.Snip");

        // -= Copy what is on screen =-
        public static Bitmap Grab(Rectangle r)
        {
            DwmFlush();
            var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            return b;
        }

        // -= Visible windows, front to back =-
        public static List<Rectangle> Windows()
        {
            var list = new List<Rectangle>();
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
                var name = new StringBuilder(64);
                GetClassName(h, name, 64);
                if (name.ToString() == "Progman" || name.ToString() == "WorkerW") return true;
                if (DwmGetWindowAttribute(h, 9, out Rect r, 16) != 0) return true;
                if (r.R - r.L > 20 && r.B - r.T > 20) list.Add(Rectangle.FromLTRB(r.L, r.T, r.R, r.B));
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static float Scale(Point p)
        {
            return GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out var x, out _) == 0 ? x / 96f : 1f;
        }

        public static void DarkTitle(IntPtr h) { var on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); }

        // -= Unassigned key, keeps the Start menu from opening when Win is let go =-
        public static void Tap() { keybd_event(0xE8, 0, 0, UIntPtr.Zero); keybd_event(0xE8, 0, 2, UIntPtr.Zero); }

        public static void Cover(IntPtr h, Rectangle r) { SetWindowPos(h, new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x40); }

        // -= Bring a window to the front from the background =-
        public static void Front(IntPtr h)
        {
            Tap();
            if (SetForegroundWindow(h) && GetForegroundWindow() == h) return;
            int me = GetCurrentThreadId(), other = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            if (other == 0 || other == me) return;
            AttachThreadInput(me, other, true);
            SetForegroundWindow(h);
            AttachThreadInput(me, other, false);
        }

        // -= Tell the copy already running to start a snip or open its settings =-
        public static void Signal(bool settings) { PostMessage(FindWindow(null, Listener), SnipMessage, (IntPtr)(settings ? 1 : 0), IntPtr.Zero); }
        public const string Listener = "Snipping-Tool.Listener";
        public static void Listen(IntPtr h) { ChangeWindowMessageFilterEx(h, SnipMessage, 1, IntPtr.Zero); }

        // -= The Windows Screenshots folder, wherever it was moved to =-
        public static string Screenshots()
        {
            if (SHGetKnownFolderPath(new Guid("b7bede81-df94-4682-a7d8-57a52620b86f"), 0, IntPtr.Zero, out var p) == 0)
                try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        }
    }
}
