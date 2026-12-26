using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TwinClip
{
    public sealed class Item { public string Text; public bool FromPhone, Pinned; public long At; }

    /// Settings and history, encrypted for this Windows user, in %AppData%\TwinClip.
    public sealed class Store
    {
        readonly string dir;
        readonly Dictionary<string, string> map = new Dictionary<string, string>();
        public readonly List<Item> Items = new List<Item>();

        public Store(string folder)
        {
            dir = folder;
            Directory.CreateDirectory(dir);
            foreach (string line in Load("settings.dat")) { int k = line.IndexOf('='); if (k > 0) map[line.Substring(0, k)] = Un64(line.Substring(k + 1)); }
            foreach (string line in Load("history.dat"))
            {
                string[] p = line.Split('|'); long at;
                if (p.Length == 4 && long.TryParse(p[0], out at)) Items.Add(new Item { At = at, FromPhone = p[1] == "1", Pinned = p[2] == "1", Text = Un64(p[3]) });
            }
            if (Code.Length == 0) Code = Crypto.NewCode();
        }

        public string Get(string k, string d) { string v; return map.TryGetValue(k, out v) ? v : d; }
        public void Set(string k, string v)
        {
            map[k] = v ?? "";
            var l = new List<string>();
            foreach (var p in map) l.Add(p.Key + "=" + To64(p.Value));
            Save("settings.dat", l);
        }
        public bool On(string k, bool d) { return Get(k, d ? "1" : "0") == "1"; }

        public string Code { get { return Get("code", ""); } set { Set("code", value); } }
        public string Relay { get { return Get("relay", ""); } set { Set("relay", value); } }
        public string Theme { get { return Get("theme", "system"); } set { Set("theme", value); } }

        public void Add(string text, bool fromPhone)
        {
            Item old = Items.Find(i => i.Text == text);
            if (old != null) Items.Remove(old);
            Items.Insert(0, new Item { Text = text, FromPhone = fromPhone, At = Msg.Now, Pinned = old != null && old.Pinned });
            Trim();
        }

        public void Trim()
        {
            if (On("clear", true)) Items.RemoveAll(i => !i.Pinned && Msg.Now - i.At > 86400000);
            for (int n = Items.Count - 1; n >= 0 && Items.Count > 200; n--) if (!Items[n].Pinned) Items.RemoveAt(n);
            SaveItems();
        }

        public void SaveItems()
        {
            var l = new List<string>();
            foreach (var i in Items) l.Add(i.At + "|" + (i.FromPhone ? "1" : "0") + "|" + (i.Pinned ? "1" : "0") + "|" + To64(i.Text));
            Save("history.dat", l);
        }

        static string To64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
        static string Un64(string s) { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch (FormatException) { return ""; } }

        string[] Load(string name)
        {
            try
            {
                byte[] b = ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(dir, name)), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(b).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            }
            catch (Exception) { return new string[0]; }
        }

        void Save(string name, List<string> lines)
        {
            try
            {
                string f = Path.Combine(dir, name);
                File.WriteAllBytes(f + ".new", ProtectedData.Protect(Encoding.UTF8.GetBytes(string.Join("\n", lines.ToArray())), null, DataProtectionScope.CurrentUser));
                File.Copy(f + ".new", f, true);
                File.Delete(f + ".new");
            }
            catch (Exception) { }
        }
    }
}
