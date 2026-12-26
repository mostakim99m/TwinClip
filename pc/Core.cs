using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace TwinClip
{
    /// Keys come from the pairing code. AES-256-CBC, then HMAC-SHA256 over everything.
    public sealed class Crypto
    {
        readonly byte[] enc = new byte[32], mac = new byte[32];
        public readonly string Room, LanTag;
        const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public static string NewCode()
        {
            byte[] b = new byte[16];
            using (var r = new RNGCryptoServiceProvider()) r.GetBytes(b);
            var s = new StringBuilder();
            for (int i = 0; i < 16; i++) { if (i > 0 && i % 4 == 0) s.Append('-'); s.Append(Letters[b[i] & 31]); }
            return s.ToString();
        }

        public static string Normalize(string code)
        {
            var s = new StringBuilder();
            foreach (char c in (code ?? "").ToUpperInvariant()) if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) s.Append(c);
            return s.ToString();
        }

        public Crypto(string code)
        {
            byte[] k;
            using (var d = new Rfc2898DeriveBytes(Encoding.ASCII.GetBytes(Normalize(code)), Encoding.ASCII.GetBytes("twinclip-v1-salt"), 100000, HashAlgorithmName.SHA256))
                k = d.GetBytes(80);
            Buffer.BlockCopy(k, 0, enc, 0, 32);
            Buffer.BlockCopy(k, 32, mac, 0, 32);
            Room = Hex(k, 64, 16);
            using (var h = SHA256.Create()) LanTag = Hex(h.ComputeHash(Encoding.ASCII.GetBytes("lan" + Room)), 0, 8);
        }

        static string Hex(byte[] b, int off, int n)
        {
            var s = new StringBuilder();
            for (int i = 0; i < n; i++) s.Append(b[off + i].ToString("x2"));
            return s.ToString();
        }

        public byte[] Seal(byte[] plain)
        {
            using (var a = Aes.Create())
            {
                a.KeySize = 256; a.Mode = CipherMode.CBC; a.Padding = PaddingMode.PKCS7; a.Key = enc; a.GenerateIV();
                byte[] ct;
                using (var e = a.CreateEncryptor()) ct = e.TransformFinalBlock(plain, 0, plain.Length);
                byte[] o = new byte[17 + ct.Length + 32];
                o[0] = 1;
                Buffer.BlockCopy(a.IV, 0, o, 1, 16);
                Buffer.BlockCopy(ct, 0, o, 17, ct.Length);
                using (var h = new HMACSHA256(mac)) Buffer.BlockCopy(h.ComputeHash(o, 0, 17 + ct.Length), 0, o, 17 + ct.Length, 32);
                return o;
            }
        }

        /// Returns null for anything that was not made with our key.
        public byte[] Open(byte[] b)
        {
            if (b == null || b.Length < 65 || b[0] != 1) return null;
            int body = b.Length - 32;
            byte[] want;
            using (var h = new HMACSHA256(mac)) want = h.ComputeHash(b, 0, body);
            int diff = 0;
            for (int i = 0; i < 32; i++) diff |= want[i] ^ b[body + i];
            if (diff != 0) return null;
            try
            {
                using (var a = Aes.Create())
                {
                    byte[] iv = new byte[16];
                    Buffer.BlockCopy(b, 1, iv, 0, 16);
                    a.KeySize = 256; a.Mode = CipherMode.CBC; a.Padding = PaddingMode.PKCS7; a.Key = enc; a.IV = iv;
                    using (var d = a.CreateDecryptor()) return d.TransformFinalBlock(b, 17, body - 17);
                }
            }
            catch (CryptographicException) { return null; }
        }
    }

    /// type: H hello, T text, A ack, P ping, O pong, G give me your clipboard, R reply to G.
    public sealed class Msg
    {
        public char Type; public string Id, From, Text; public long Ts;
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static long Now { get { return (long)(DateTime.UtcNow - Epoch).TotalMilliseconds; } }

        public Msg(char type, string text) { Type = type; From = "pc"; Text = text; Id = Guid.NewGuid().ToString("N"); Ts = Now; }

        public byte[] Bytes() { return new UTF8Encoding(false).GetBytes(Type + "\n" + Id + "\n" + From + "\n" + Ts + "\n" + Text); }

        public static Msg Parse(byte[] b)
        {
            if (b == null) return null;
            string[] p = Encoding.UTF8.GetString(b).Split(new[] { '\n' }, 5);
            long ts;
            if (p.Length < 5 || p[0].Length != 1 || !long.TryParse(p[3], out ts)) return null;
            return new Msg(p[0][0], p[4]) { Id = p[1], From = p[2], Ts = ts };
        }
    }

    public enum Route { Off, Lan, Net }

    /// PC side of the bridge. It finds the phone and connects out to it, so Windows needs no firewall exception.
    public sealed class Link
    {
        public const int UdpPort = 47820, TcpPort = 47821, MaxText = 200000;

        sealed class Conn { public TcpClient C; public Stream S; public long Seen; public readonly object Gate = new object(); }
        sealed class Pending { public Msg M; public long Next, Wait = 2500; public int Tries; }

        public event Action<string> TextIn, Reply, Delivered, PhoneAt;
        public event Action<Route> Status;

        readonly Crypto crypto;
        readonly int udpPort;
        volatile bool run = true;
        volatile Conn lan;
        volatile ClientWebSocket ws;
        volatile string relay;
        long netSeen;
        Route route = Route.Off;
        readonly object gate = new object();
        readonly SemaphoreSlim wsGate = new SemaphoreSlim(1, 1);
        readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        readonly Dictionary<string, bool> seen = new Dictionary<string, bool>();
        readonly Queue<string> seenOrder = new Queue<string>();
        readonly AutoResetEvent wake = new AutoResetEvent(false), look = new AutoResetEvent(false);
        List<string> phone = new List<string>();

        public Link(Crypto c, string relayUrl, string lastPhone, int udp = UdpPort)
        {
            crypto = c; relay = relayUrl ?? ""; udpPort = udp;
            if (!string.IsNullOrEmpty(lastPhone)) phone.AddRange(lastPhone.Split(','));
        }

        public Route Route { get { return route; } }

        public void Start() { Run(Search); Run(RelayLoop); Run(Tick); }
        static void Run(ThreadStart f) { new Thread(f) { IsBackground = true }.Start(); }

        public void Stop()
        {
            run = false;
            Drop(lan);
            wake.Set(); look.Set();
            var w = ws; if (w != null) w.Abort();
        }

        public void SetRelay(string url)
        {
            relay = url ?? "";
            var w = ws; if (w != null) w.Abort();
            Send(new Msg('H', relay));
            wake.Set();
        }

        /// Call after sleep or a network change.
        public void Kick() { Drop(lan); var w = ws; if (w != null) w.Abort(); wake.Set(); look.Set(); }

        public void SendText(string text)
        {
            var p = new Pending { M = new Msg('T', text) };
            p.Next = Msg.Now + p.Wait;
            lock (pending) pending[p.M.Id] = p;
            Send(p.M);
        }

        public void AskPhone() { Send(new Msg('G', "")); }

        void Send(Msg m, bool preferNet = false)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    byte[] b = crypto.Seal(m.Bytes());
                    if (preferNet && ws != null) { ViaNet(b); return; }
                    if (!ViaLan(lan, b)) ViaNet(b);
                }
                catch (Exception) { }
            });
        }

        static void Drop(Conn c) { if (c != null) try { c.C.Close(); } catch (Exception) { } }

        static bool ViaLan(Conn c, byte[] b)
        {
            if (c == null) return false;
            byte[] f = new byte[b.Length + 4];
            f[0] = (byte)(b.Length >> 24); f[1] = (byte)(b.Length >> 16); f[2] = (byte)(b.Length >> 8); f[3] = (byte)b.Length;
            Buffer.BlockCopy(b, 0, f, 4, b.Length);
            try { lock (c.Gate) { c.S.Write(f, 0, f.Length); c.S.Flush(); } return true; }
            catch (Exception) { Drop(c); return false; }
        }

        bool ViaNet(byte[] b)
        {
            var w = ws;
            if (w == null || w.State != WebSocketState.Open) return false;
            return WsSend(w, b, WebSocketMessageType.Binary);
        }

        bool WsSend(ClientWebSocket w, byte[] b, WebSocketMessageType t)
        {
            wsGate.Wait();
            try
            {
                using (var cts = new CancellationTokenSource(10000))
                    w.SendAsync(new ArraySegment<byte>(b), t, true, cts.Token).GetAwaiter().GetResult();
                return true;
            }
            catch (Exception) { w.Abort(); return false; }
            finally { wsGate.Release(); }
        }

        void Search()
        {
            while (run)
            {
                if (lan == null)
                {
                    var found = new List<string>();
                    try { Broadcast(found); } catch (Exception) { }
                    lock (gate) foreach (var p in phone) if (!found.Contains(p)) found.Add(p);
                    foreach (var at in found) { if (!run || lan != null) break; Dial(at); }
                }
                look.WaitOne(lan == null ? 2000 : 15000);   // look often while the phone is away, so a phone that joins the Wi-Fi is found quickly
            }
        }

        void Broadcast(List<string> found)
        {
            byte[] ask = Encoding.ASCII.GetBytes("TWC1?" + crypto.LanTag);
            string head = "TWC1!" + crypto.LanTag;
            using (var u = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
            {
                u.EnableBroadcast = true;
                foreach (var to in Broadcasts()) try { u.Send(ask, ask.Length, new IPEndPoint(to, udpPort)); } catch (SocketException) { }
                u.Client.ReceiveTimeout = 700;
                long end = Msg.Now + 1200;
                while (Msg.Now < end && found.Count == 0)
                {
                    IPEndPoint from = null;
                    byte[] b;
                    try { b = u.Receive(ref from); } catch (SocketException) { break; }
                    string s = Encoding.ASCII.GetString(b);
                    int port;
                    if (s.StartsWith(head, StringComparison.Ordinal) && int.TryParse(s.Substring(head.Length), out port)) found.Add(from.Address + ":" + port);
                }
            }
        }

        /// Every adapter's own broadcast address, because 255.255.255.255 only leaves through one of them.
        static IEnumerable<IPAddress> Broadcasts()
        {
            var all = new List<IPAddress> { IPAddress.Broadcast };
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var a in n.GetIPProperties().UnicastAddresses)
                    {
                        if (a.Address.AddressFamily != AddressFamily.InterNetwork || a.IPv4Mask == null) continue;
                        byte[] ip = a.Address.GetAddressBytes(), m = a.IPv4Mask.GetAddressBytes();
                        for (int i = 0; i < 4; i++) ip[i] = (byte)(ip[i] | ~m[i]);
                        all.Add(new IPAddress(ip));
                    }
                }
            }
            catch (Exception) { }
            return all;
        }

        void Dial(string at)
        {
            int k = at.LastIndexOf(':'), port;
            if (k < 1 || !int.TryParse(at.Substring(k + 1), out port)) return;
            var c = new Conn { C = new TcpClient(AddressFamily.InterNetwork) };
            try
            {
                if (!c.C.ConnectAsync(at.Substring(0, k), port).Wait(1500)) { Drop(c); return; }
                c.C.NoDelay = true;
                c.S = c.C.GetStream();
                c.S.WriteTimeout = 4000;
                c.S.ReadTimeout = 5000;
                if (!ViaLan(c, crypto.Seal(new Msg('H', relay).Bytes()))) return;
                Msg m = Read(LanFrame(c.S, 4096));
                if (m == null) { Drop(c); return; }
                c.Seen = Msg.Now;
                c.S.ReadTimeout = 50000;
                lan = c;
                SetPhone(at);
                Handle(m, c);
                SetStatus();
                Run(delegate { LanRead(c); });
            }
            catch (Exception) { Drop(c); }
        }

        void LanRead(Conn c)
        {
            try
            {
                while (run)
                {
                    Msg m = Read(LanFrame(c.S, 1 << 20));
                    if (m == null) continue;
                    c.Seen = Msg.Now;
                    Handle(m, c);
                }
            }
            catch (Exception) { }
            Drop(c);
            if (lan == c) lan = null;
            SetStatus();
            look.Set();
        }

        static byte[] LanFrame(Stream s, int max)
        {
            byte[] h = Fill(s, 4);
            int n = (h[0] << 24) | (h[1] << 16) | (h[2] << 8) | h[3];
            if (n < 65 || n > max) throw new IOException("bad frame");
            return Fill(s, n);
        }

        static byte[] Fill(Stream s, int n)
        {
            byte[] b = new byte[n];
            for (int i = 0; i < n; ) { int r = s.Read(b, i, n - i); if (r <= 0) throw new EndOfStreamException(); i += r; }
            return b;
        }

        void RelayLoop()
        {
            int retry = 0;
            while (run)
            {
                string url = relay;
                if (url.Length > 0)
                {
                    var w = new ClientWebSocket();
                    try
                    {
                        w.Options.KeepAliveInterval = TimeSpan.FromSeconds(60);
                        string b = url.TrimEnd('/');
                        b = b.StartsWith("http://") ? "ws://" + b.Substring(7) : b.StartsWith("https://") ? "wss://" + b.Substring(8) : b;
                        using (var cts = new CancellationTokenSource(12000)) w.ConnectAsync(new Uri(b + "/r/" + crypto.Room), cts.Token).GetAwaiter().GetResult();
                        ws = w;
                        retry = 0;
                        WsSend(w, crypto.Seal(new Msg('H', relay).Bytes()), WebSocketMessageType.Binary);
                        byte[] buf = new byte[16384];
                        while (run && url == relay)
                        {
                            var all = new MemoryStream();
                            WebSocketReceiveResult r;
                            do
                            {
                                using (var cts = new CancellationTokenSource(150000)) r = w.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token).GetAwaiter().GetResult();
                                if (r.MessageType == WebSocketMessageType.Close) throw new IOException("closed");
                                all.Write(buf, 0, r.Count);
                                if (all.Length > 1 << 20) throw new IOException("too big");
                            } while (!r.EndOfMessage);
                            if (r.MessageType != WebSocketMessageType.Binary) continue;
                            Msg m = Read(all.ToArray());
                            if (m == null) continue;
                            Interlocked.Exchange(ref netSeen, Msg.Now);
                            Handle(m, null);
                            SetStatus();
                        }
                    }
                    catch (Exception) { }
                    ws = null;
                    w.Abort();
                    Interlocked.Exchange(ref netSeen, 0);
                    SetStatus();
                }
                if (!run) return;
                if (url != relay) continue;
                if (wake.WaitOne(url.Length == 0 ? 600000 : Math.Min(60000, 1000 << Math.Min(retry++, 6)))) retry = 0;
            }
        }

        void Tick()
        {
            long lanPing = 0, netPing = 0, relayPing = 0;
            while (run)
            {
                Thread.Sleep(500);
                long now = Msg.Now;
                var c = lan;
                var w = ws;
                if (c != null && now - c.Seen > 48000) Drop(c);
                else if (c != null && now - lanPing > 20000) { lanPing = now; try { ViaLan(c, crypto.Seal(new Msg('P', "").Bytes())); } catch (Exception) { } }
                if (w != null && w.State == WebSocketState.Open)
                {
                    if (now - relayPing > 50000) { relayPing = now; WsSend(w, Encoding.ASCII.GetBytes("ping"), WebSocketMessageType.Text); }
                    // Also keeps the phone's mobile connection from being dropped while its screen is off.
                    if (now - netPing > 45000 && Interlocked.Read(ref netSeen) > 0) { netPing = now; ViaNet(crypto.Seal(new Msg('P', "").Bytes())); }
                }
                if (c != null || w != null) Flush(now, false);
                SetStatus();
            }
        }

        void Flush(long now, bool force)
        {
            var due = new List<Pending>();
            lock (pending)
            {
                var old = new List<string>();
                foreach (var p in pending.Values)
                {
                    if (now - p.M.Ts > 86400000) old.Add(p.M.Id);
                    else if (force || p.Next <= now) { p.Tries++; p.Wait = Math.Min(60000, p.Wait * 2); p.Next = now + p.Wait; due.Add(p); }
                }
                foreach (var id in old) pending.Remove(id);
            }
            foreach (var p in due) Send(p.M, !force && p.Tries % 2 == 1);
        }

        Msg Read(byte[] b)
        {
            Msg m = Msg.Parse(crypto.Open(b));
            return m == null || m.From != "ph" || Math.Abs(Msg.Now - m.Ts) > 172800000L ? null : m;
        }

        void Answer(Msg m, Conn c) { try { byte[] b = crypto.Seal(m.Bytes()); if (c != null) ViaLan(c, b); else ViaNet(b); } catch (Exception) { } }

        void Handle(Msg m, Conn c)
        {
            switch (m.Type)
            {
                case 'H': Where(m.Text); if (c == null) Answer(new Msg('O', ""), null); Flush(Msg.Now, true); break;
                case 'O': if (m.Text.Length > 0) { Where(m.Text); Flush(Msg.Now, true); } break;
                case 'P': Answer(new Msg('O', ""), c); break;
                case 'A':
                    Pending p;
                    lock (pending) { if (!pending.TryGetValue(m.Text, out p)) break; pending.Remove(m.Text); }
                    if (Delivered != null) Delivered(p.M.Text);
                    break;
                case 'T': Answer(new Msg('A', m.Id), c); if (Fresh(m.Id) && TextIn != null) TextIn(m.Text); break;
                case 'R': if (Fresh(m.Id) && Reply != null) Reply(m.Text); break;
            }
        }

        /// The phone tells us its own Wi-Fi addresses, which helps on routers that block broadcasts.
        void Where(string text)
        {
            string[] p = text.Split('|');
            if (p.Length != 2 || p[0].Length == 0) return;
            var l = new List<string>();
            foreach (string ip in p[0].Split(',')) if (l.Count < 4) l.Add(ip + ":" + p[1]);
            lock (gate) phone = l;
            if (lan == null) look.Set();
        }

        void SetPhone(string at)
        {
            lock (gate) { phone.Remove(at); phone.Insert(0, at); }
            if (PhoneAt != null) PhoneAt(at);
        }

        bool Fresh(string id)
        {
            lock (seen)
            {
                if (seen.ContainsKey(id)) return false;
                seen[id] = true; seenOrder.Enqueue(id);
                if (seenOrder.Count > 1000) seen.Remove(seenOrder.Dequeue());
                return true;
            }
        }

        void SetStatus()
        {
            Route r = lan != null ? Route.Lan : ws != null && Msg.Now - Interlocked.Read(ref netSeen) < 130000 ? Route.Net : Route.Off;
            lock (seenOrder) { if (r == route) return; route = r; }
            if (Status != null) Status(r);
        }
    }
}
