// --== WIN + SHIFT + S ==--
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SnippingTool
{
    class Hotkey
    {
        // --== VARIABLES ==--
        const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12, LWin = 0x5B, RWin = 0x5C, S = 0x53, Print = 0x2C;
        readonly Native.HookProc proc;
        readonly HashSet<int> held = new HashSet<int>();
        IntPtr hook;
        public volatile bool PrintScreen, Snipping;
        public event Action Pressed;
        public event Action<Keys> Key;

        // -= The hook gets its own thread so a busy window never delays typing =-
        public Hotkey()
        {
            proc = OnKey;
            var t = new Thread(() =>
            {
                Hook();
                var again = new System.Windows.Forms.Timer { Interval = 60000 };
                again.Tick += (s, e) => Hook();
                again.Start();
                Application.Run();
            }) { IsBackground = true, Priority = ThreadPriority.Highest };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        // -= Windows drops a slow hook without saying so, so it is set again every minute =-
        void Hook()
        {
            var old = hook;
            hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);
            if (old != IntPtr.Zero) Native.UnhookWindowsHookEx(old);
        }

        static bool Down(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code < 0) return Native.CallNextHookEx(hook, code, w, l);
            var vk = Marshal.ReadInt32(l);
            var down = (int)w == 0x100 || (int)w == 0x104;
            if (!down) return held.Remove(vk) ? (IntPtr)1 : Native.CallNextHookEx(hook, code, w, l);
            if (held.Contains(vk)) return (IntPtr)1;

            var plain = !Down(Ctrl) && !Down(Alt);
            var win = Down(LWin) || Down(RWin);
            if (plain && ((vk == S && win && Down(Shift)) || (vk == Print && PrintScreen && !win && !Down(Shift))))
            {
                held.Add(vk);
                if (win) Native.Tap();
                Pressed?.Invoke();
                return (IntPtr)1;
            }
            if (Snipping && plain && !win && (vk == (int)Keys.Escape || (vk >= (int)Keys.D1 && vk <= (int)Keys.D5)))
            {
                held.Add(vk);
                Key?.Invoke((Keys)vk);
                return (IntPtr)1;
            }
            return Native.CallNextHookEx(hook, code, w, l);
        }
    }
}
