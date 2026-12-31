// Legacy Unbound Patcher: keeps the two text files that Hailstone needs for the Legacy Unbound server up to date.
// It fetches spells_us.txt and dbstr_us.txt from the server's own public address, checks them against the server's list, and puts them
// into servers\<name>\assets of the player's Hailstone. It reads no account names or passwords. (Extras.cs brings the extra models and zones.)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LegacyUnbound {
  /// A problem the player can understand and do something about.
  public class PatchProblem : Exception { public PatchProblem(string words) : base(words) {} public PatchProblem(string words, Exception why) : base(words, why) {} }

  public class Wanted { public string Name, Md5; public long Size; }

  public class Patcher {
    public const string Address = "https://13.glyph.bestemu.com/patch/";
    public const string World = "Legacy Unbound";
    public static readonly string[] Files = { "dbstr_us.txt", "spells_us.txt" };   // nothing else is ever fetched, whatever the list says
    const long Most = 200L * 1024 * 1024;

    readonly string address;
    public Action<string, double> Say = delegate { };   // what is going on, and how far (0 to 1)
    public Func<string, bool> IsRunning = HailstoneRunning;
    public Patcher(string address) { this.address = address; }

    public static bool IsHailstone(string folder) {
      try { return !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, "hailstone.exe")); } catch (ArgumentException) { return false; }
    }

    /// The assets folder of every saved server that is Legacy Unbound. Of server.ini only the server's name and the worlds' names are looked at.
    public static List<string> AssetFolders(string hailstone) {
      var found = new List<string>();
      string servers = Path.Combine(hailstone, "servers");
      if (!Directory.Exists(servers)) return found;
      foreach (string d in Directory.GetDirectories(servers)) {
        string ini = Path.Combine(d, "server.ini");
        if (!File.Exists(ini)) continue;
        foreach (string line in File.ReadLines(ini)) {
          string l = line.Trim();
          if (!l.StartsWith("name=", StringComparison.OrdinalIgnoreCase) && !l.StartsWith("world=", StringComparison.OrdinalIgnoreCase)) continue;
          if (l.IndexOf(World, StringComparison.OrdinalIgnoreCase) < 0) continue;
          found.Add(Path.Combine(d, "assets"));
          break;
        }
      }
      return found;
    }

    public static bool HailstoneRunning(string hailstone) {
      string exe = Path.GetFullPath(Path.Combine(hailstone, "hailstone.exe"));
      foreach (Process p in Process.GetProcessesByName("hailstone")) {
        using (p) {
          try { if (string.Equals(Path.GetFullPath(p.MainModule.FileName), exe, StringComparison.OrdinalIgnoreCase)) return true; }
          catch (Exception) { return true; }   // it cannot be told which one it is: better safe
        }
      }
      return false;
    }

    /// The server's list: "- name:", "md5:" and "size:" lines.
    public static List<Wanted> ReadList(string text) {
      var all = new List<Wanted>();
      Wanted now = null;
      foreach (string raw in text.Split('\n')) {
        string l = raw.Trim();
        Match m = Regex.Match(l, "^- name:\\s*\"?([^\"]+?)\"?$");
        if (m.Success) { now = new Wanted { Name = m.Groups[1].Value }; all.Add(now); continue; }
        if (now == null) continue;
        m = Regex.Match(l, "^md5:\\s*\"?([0-9a-fA-F]{32})\"?$");
        if (m.Success) now.Md5 = m.Groups[1].Value.ToLowerInvariant();
        m = Regex.Match(l, "^size:\\s*(\\d{1,12})$");
        if (m.Success) now.Size = long.Parse(m.Groups[1].Value);
      }
      var wanted = new List<Wanted>();
      foreach (string f in Files) {
        Wanted w = all.Find(delegate(Wanted x) { return x.Name == "rof/" + f; });
        if (w == null || w.Md5 == null || w.Size < 1 || w.Size > Most) throw new PatchProblem("The server's file list could not be read. Please try again later.");
        wanted.Add(new Wanted { Name = f, Md5 = w.Md5, Size = w.Size });
      }
      return wanted;
    }

    public static string Md5(string file) {
      using (var md5 = MD5.Create()) using (var s = File.OpenRead(file)) return Hex(md5.ComputeHash(s));
    }
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

    static bool IsRight(string file, Wanted w) { return File.Exists(file) && new FileInfo(file).Length == w.Size && Md5(file) == w.Md5; }

    Stream Open(string what, out HttpWebResponse answer) {
      var q = (HttpWebRequest)WebRequest.Create(address + what);
      q.UserAgent = "LegacyUnboundPatcher/1.1"; q.Timeout = 20000; q.ReadWriteTimeout = 20000; q.AllowAutoRedirect = false;
      q.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
      answer = (HttpWebResponse)q.GetResponse();
      if (answer.StatusCode != HttpStatusCode.OK) { answer.Close(); throw new WebException("answer " + (int)answer.StatusCode); }
      return answer.GetResponseStream();
    }

    List<Wanted> GetList() {
      HttpWebResponse a;
      using (Stream s = Open("", out a)) using (a) {
        var b = new byte[65536]; int n = 0, k;
        while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k;
        return ReadList(Encoding.UTF8.GetString(b, 0, n));
      }
    }

    /// One file, to a name of its own beside the real one. True when it is the one the list names.
    bool Fetch(Wanted w, string part, Action<long> came) {
      HttpWebResponse a;
      using (Stream s = Open("rof/" + w.Name, out a)) using (a) using (var md5 = MD5.Create()) {
        long n = 0;
        using (var o = File.Create(part)) {
          var b = new byte[81920]; int k;
          while ((k = s.Read(b, 0, b.Length)) > 0) {
            n += k;
            if (n > w.Size) return false;
            o.Write(b, 0, k); md5.TransformBlock(b, 0, k, null, 0); came(n);
          }
        }
        md5.TransformFinalBlock(new byte[0], 0, 0);
        return n == w.Size && Hex(md5.Hash) == w.Md5;
      }
    }

    /// Brings everything up to date; the answer is how many files were renewed. Nothing is replaced until all of them have come whole.
    public int Run(string hailstone) {
      if (!IsHailstone(hailstone)) throw new PatchProblem("Hailstone was not found in this folder. Press Change folder and pick the folder that has hailstone.exe in it.");
      List<string> places = AssetFolders(hailstone);
      if (places.Count == 0) throw new PatchProblem("Your Hailstone does not have the Legacy Unbound server yet. Add it in Hailstone's server list with the name \"Legacy Unbound\", then press Check again.");
      var parts = new List<KeyValuePair<string, string>>();
      try {
        for (int round = 1; ; round++) {
          Say("Asking the server for its list...", 0);
          List<Wanted> list = GetList();
          Say("Checking your files...", 0);
          var need = new List<KeyValuePair<Wanted, string>>();
          foreach (string p in places) foreach (Wanted w in list) if (!IsRight(Path.Combine(p, w.Name), w)) need.Add(new KeyValuePair<Wanted, string>(w, p));
          if (need.Count == 0) { Say("Everything is up to date.", 1); return 0; }
          if (IsRunning(hailstone)) throw new PatchProblem("There are new files, but Hailstone is open. Close it, then press Check again.");
          long all = 0, done = 0;
          foreach (var x in need) all += x.Key.Size;
          bool good = true;
          foreach (var x in need) {
            Directory.CreateDirectory(x.Value);
            string to = Path.Combine(x.Value, x.Key.Name), part = to + ".lu-part";
            parts.Add(new KeyValuePair<string, string>(part, to));
            long before = done; string name = x.Key.Name;
            if (!Fetch(x.Key, part, delegate(long n) { Say("Downloading " + name + "...", (double)(before + n) / all); })) { good = false; break; }
            done += x.Key.Size;
          }
          if (good) {
            if (IsRunning(hailstone)) throw new PatchProblem("Hailstone was opened during the download. Close it, then press Check again.");
            foreach (var x in parts) { if (File.Exists(x.Value)) File.Replace(x.Key, x.Value, null); else File.Move(x.Key, x.Value); }
            Say(need.Count == 1 ? "One file was updated." : need.Count + " files were updated.", 1);
            return need.Count;
          }
          Clean(parts);   // (the server may have put up new files in between: look at the list again)
          if (round == 3) throw new PatchProblem("The files did not arrive whole. Your old files are still there. Please try again later.");
        }
      }
      catch (WebException e) { throw new PatchProblem("The server's files could not be reached. Check your internet connection, or try again later. Your files were not changed.", e); }
      catch (UnauthorizedAccessException e) { throw new PatchProblem("Windows does not let the patcher write into the Hailstone folder. Move Hailstone out of protected folders such as Program Files, then try again.", e); }
      catch (IOException e) { throw new PatchProblem("A file could not be saved, or the download broke off. Check your internet connection and the free space on the disk, then try again.", e); }
      finally { Clean(parts); }
    }

    static void Clean(List<KeyValuePair<string, string>> parts) {
      foreach (var x in parts) try { if (File.Exists(x.Key)) File.Delete(x.Key); } catch (Exception) { }
      parts.Clear();
    }
  }
}
