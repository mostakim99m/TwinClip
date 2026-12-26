using System;
using System.Collections.Generic;
using System.Text;

namespace TwinClip
{
    /// Minimal QR encoder: byte mode, error level L, versions 1 to 6 (up to 134 bytes).
    public static class Qr
    {
        static readonly int[] Ec = { 0, 7, 10, 15, 20, 26, 18 }, Data = { 0, 19, 34, 55, 80, 108, 68 }, Blocks = { 0, 1, 1, 1, 1, 1, 2 };

        public static bool[,] Make(string text)
        {
            byte[] src = Encoding.UTF8.GetBytes(text);
            int v = 1;
            while (v <= 6 && Data[v] * Blocks[v] < src.Length + 2) v++;
            if (v > 6) throw new ArgumentException("QR text too long");
            int total = Data[v] * Blocks[v], n = 17 + 4 * v;

            var bits = new List<bool>();
            Put(bits, 4, 4); Put(bits, src.Length, 8);
            foreach (byte b in src) Put(bits, b, 8);
            for (int i = 0; i < 4 && bits.Count < total * 8; i++) bits.Add(false);
            while (bits.Count % 8 != 0) bits.Add(false);
            byte[] data = new byte[total];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i / 8] |= (byte)(128 >> (i % 8));
            for (int i = bits.Count / 8, k = 0; i < total; i++, k++) data[i] = (byte)(k % 2 == 0 ? 0xEC : 0x11);

            var parts = new List<byte[]>(); var ecc = new List<byte[]>();
            for (int b = 0; b < Blocks[v]; b++)
            {
                byte[] d = new byte[Data[v]];
                Array.Copy(data, b * Data[v], d, 0, d.Length);
                parts.Add(d); ecc.Add(Remainder(d, Ec[v]));
            }
            var all = new List<byte>();
            for (int i = 0; i < Data[v]; i++) foreach (var d in parts) all.Add(d[i]);
            for (int i = 0; i < Ec[v]; i++) foreach (var e in ecc) all.Add(e[i]);

            bool[,] m = new bool[n, n], used = new bool[n, n];
            Finder(m, used, 0, 0); Finder(m, used, n - 7, 0); Finder(m, used, 0, n - 7);
            for (int i = 8; i < n - 8; i++) { Set(m, used, i, 6, i % 2 == 0); Set(m, used, 6, i, i % 2 == 0); }
            if (v > 1)
            {
                int c = n - 7;
                for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) Set(m, used, c + x, c + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
            }
            Format(m, used, n, 0);

            int at = 0;
            for (int right = n - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int k = 0; k < n; k++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j, y = ((right + 1) & 2) == 0 ? n - 1 - k : k;
                        if (used[x, y]) continue;
                        if (at < all.Count * 8) { m[x, y] = (all[at / 8] >> (7 - at % 8) & 1) == 1; at++; }
                    }
            }

            bool[,] best = null; int low = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                var t = (bool[,])m.Clone();
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (!used[x, y] && Mask(mask, x, y)) t[x, y] = !t[x, y];
                Format(t, used, n, mask);
                int s = Penalty(t, n);
                if (s < low) { low = s; best = t; }
            }
            return best;
        }

        static void Put(List<bool> b, int v, int n) { for (int i = n - 1; i >= 0; i--) b.Add((v >> i & 1) == 1); }
        static void Set(bool[,] m, bool[,] u, int x, int y, bool v) { m[x, y] = v; u[x, y] = true; }

        static void Finder(bool[,] m, bool[,] u, int ox, int oy)
        {
            int n = m.GetLength(0);
            for (int y = -1; y <= 7; y++) for (int x = -1; x <= 7; x++)
                {
                    int px = ox + x, py = oy + y;
                    if (px < 0 || py < 0 || px >= n || py >= n) continue;
                    int r = Math.Max(Math.Abs(x - 3), Math.Abs(y - 3));
                    Set(m, u, px, py, r != 2 && r != 4);
                }
        }

        static void Format(bool[,] m, bool[,] u, int n, int mask)
        {
            int d = 1 << 3 | mask, r = d;
            for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537;
            int f = (d << 10 | r) ^ 0x5412;
            Func<int, bool> bit = i => (f >> i & 1) == 1;
            for (int i = 0; i <= 5; i++) Set(m, u, 8, i, bit(i));
            Set(m, u, 8, 7, bit(6)); Set(m, u, 8, 8, bit(7)); Set(m, u, 7, 8, bit(8));
            for (int i = 9; i < 15; i++) Set(m, u, 14 - i, 8, bit(i));
            for (int i = 0; i < 8; i++) Set(m, u, n - 1 - i, 8, bit(i));
            for (int i = 8; i < 15; i++) Set(m, u, 8, n - 15 + i, bit(i));
            Set(m, u, 8, n - 8, true);
        }

        static bool Mask(int k, int x, int y)
        {
            switch (k)
            {
                case 0: return (x + y) % 2 == 0;
                case 1: return y % 2 == 0;
                case 2: return x % 3 == 0;
                case 3: return (x + y) % 3 == 0;
                case 4: return (x / 3 + y / 2) % 2 == 0;
                case 5: return x * y % 2 + x * y % 3 == 0;
                case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
                default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
            }
        }

        static int Penalty(bool[,] m, int n)
        {
            int s = 0, dark = 0;
            for (int a = 0; a < n; a++)
                for (int dir = 0; dir < 2; dir++)
                {
                    int run = 0; bool last = false;
                    for (int b = 0; b < n; b++)
                    {
                        bool v = dir == 0 ? m[b, a] : m[a, b];
                        if (dir == 0 && v) dark++;
                        if (b > 0 && v == last) { run++; if (run == 5) s += 3; else if (run > 5) s++; } else run = 1;
                        last = v;
                    }
                }
            for (int y = 0; y < n - 1; y++) for (int x = 0; x < n - 1; x++) if (m[x, y] == m[x + 1, y] && m[x, y] == m[x, y + 1] && m[x, y] == m[x + 1, y + 1]) s += 3;
            return s + Math.Abs(dark * 20 - n * n * 10) / (n * n) * 10;
        }

        static byte[] Remainder(byte[] data, int deg)
        {
            byte[] g = new byte[deg]; g[deg - 1] = 1;
            int root = 1;
            for (int i = 0; i < deg; i++)
            {
                for (int j = 0; j < deg; j++) { g[j] = Mul(g[j], root); if (j + 1 < deg) g[j] ^= g[j + 1]; }
                root = Mul((byte)root, 2);
            }
            byte[] r = new byte[deg];
            foreach (byte b in data)
            {
                byte f = (byte)(b ^ r[0]);
                Array.Copy(r, 1, r, 0, deg - 1); r[deg - 1] = 0;
                for (int i = 0; i < deg; i++) r[i] ^= Mul(g[i], f);
            }
            return r;
        }

        static byte Mul(byte x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; }
            return (byte)z;
        }
    }
}
