using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TwinClip
{
    public static class Native
    {
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);

        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
        [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MOUSE m; [FieldOffset(0)] public KEY k; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSE { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEY { public ushort vk, scan; public uint flags, time; public IntPtr extra; }

        static INPUT Key(int vk, bool up) { var i = new INPUT { type = 1 }; i.u.k = new KEY { vk = (ushort)vk, flags = up ? 2u : 0u }; return i; }

        /// Sends Ctrl+key. Ctrl goes down before Alt is let go, otherwise a lone Alt would open the app's menu.
        public static void Ctrl(int vk)
        {
            var l = new List<INPUT> { Key(0xA2, false) };
            foreach (int m in new[] { 0xA4, 0xA5, 0xA0, 0xA1, 0x5B, 0x5C }) if ((GetAsyncKeyState(m) & 0x8000) != 0) l.Add(Key(m, true));
            l.Add(Key(vk, false)); l.Add(Key(vk, true)); l.Add(Key(0xA2, true));
            SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        /// Waits (at most ms) until the keys of a shortcut are let go.
        public static void WaitKeysUp(Keys k, int ms)
        {
            var vks = new List<int> { (int)(k & Keys.KeyCode) };
            if ((k & Keys.Alt) != 0) vks.Add(0x12); if ((k & Keys.Control) != 0) vks.Add(0x11); if ((k & Keys.Shift) != 0) vks.Add(0x10);
            int end = Environment.TickCount + ms;
            while (Environment.TickCount < end)
            {
                bool down = false;
                foreach (int v in vks) if ((GetAsyncKeyState(v) & 0x8000) != 0) down = true;
                if (!down) return;
                System.Threading.Thread.Sleep(15);
            }
        }

        public static bool Register(IntPtr h, int id, Keys k)
        {
            UnregisterHotKey(h, id);
            uint mod = 0x4000;
            if ((k & Keys.Alt) != 0) mod |= 1; if ((k & Keys.Control) != 0) mod |= 2; if ((k & Keys.Shift) != 0) mod |= 4;
            return RegisterHotKey(h, id, mod, (uint)(k & Keys.KeyCode));
        }

        public static string Name(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            string s = c >= Keys.D0 && c <= Keys.D9 ? ((char)('0' + (c - Keys.D0))).ToString() : c.ToString();
            return ((k & Keys.Control) != 0 ? "Ctrl+" : "") + ((k & Keys.Alt) != 0 ? "Alt+" : "") + ((k & Keys.Shift) != 0 ? "Shift+" : "") + s;
        }
    }
}
