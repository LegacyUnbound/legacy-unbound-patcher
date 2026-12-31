// The extra models, zones, sounds and maps the server uses. They come from the official patch server, straight to the player: only the files that
// the player's own EverQuest folder lacks or has in another version. They go into the server's own folder in Hailstone (servers\<name>\assets), which
// Hailstone reads before the EverQuest folder. The EverQuest folder itself is only read. This is no way to get the game: without a whole RoF2 client it stops.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LegacyUnbound {
  public class Extras {
    public const string Address = "https://patch.bestemu.com/live/";
    const string ListName = "filelist_rof.yml", Ours = "legacy-unbound-patcher.txt";
    static readonly HashSet<string> Kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".s3d", ".eqg", ".zon", ".emt", ".edd", ".txt", ".dds", ".tga", ".bmp", ".jpg", ".mp3", ".wav", ".xmi", ".pfs", ".dat", ".xml", ".ter", ".mod", ".lit" };
    static readonly string[] NotFolders = { "legendsofnorrath/", "nms", "hailstone/", "logs/", "userdata/", "voice/", "storyline/", "extra/", "mozilla/", "launchpad" };
    static readonly HashSet<string> NotFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "spells_us.txt", "dbstr_us.txt", "eqhost.txt" };   // (the first two come from the server itself)

    readonly string address, cacheFile;
    public Action<string, double> Say = delegate { };
    public Func<string, bool> IsRunning = Patcher.HailstoneRunning;
    public long Most = 3L * 1024 * 1024 * 1024;   // more than this is not a patch but a game
    public volatile bool Stop;
    public Extras(string address, string cacheFile) { this.address = address; this.cacheFile = cacheFile; }

    /// The EverQuest folder that Hailstone uses. Of hailstone.ini only this one setting is looked at.
    public static string GameFolder(string hailstone) {
      string ini = Path.Combine(hailstone, "hailstone.ini");
      if (!File.Exists(ini)) return null;
      foreach (string line in File.ReadLines(ini)) {
        string l = line.Trim();
        if (l.StartsWith("assets.path=", StringComparison.OrdinalIgnoreCase)) { l = l.Substring(12).Trim().Trim('"'); return l == "" ? null : Path.Combine(hailstone, l); }
      }
      return null;
    }

    public static bool Allowed(string rel) {
      if (rel.Length == 0 || rel.Length > 180 || rel.IndexOfAny(new[] { ':', '\\', '*', '?', '"', '<', '>', '|' }) >= 0) return false;
      foreach (string part in rel.Split('/')) if (part == "" || part.Trim('.', ' ') == "" || part.EndsWith(".") || part.EndsWith(" ")) return false;
      foreach (char c in rel) if (c < 32) return false;
      foreach (string f in NotFolders) if (rel.StartsWith(f, StringComparison.OrdinalIgnoreCase) && rel.IndexOf('/') > 0) return false;
      return Kinds.Contains(Path.GetExtension(rel)) && !NotFiles.Contains(Path.GetFileName(rel));
    }

    public static List<Wanted> ReadList(string text) {
      var all = new List<Wanted>();
      int i = text.IndexOf("\ndownloads:", StringComparison.Ordinal);
      if (i < 0) throw new PatchProblem("The list of the extra files could not be read.");
      Wanted now = null;
      foreach (string raw in text.Substring(i).Split('\n')) {
        string l = raw.Trim();
        if (l.StartsWith("- name:")) { now = new Wanted { Name = l.Substring(7).Trim().Trim('"') }; all.Add(now); }
        else if (now != null && l.StartsWith("md5:")) now.Md5 = l.Substring(4).Trim().Trim('"').ToLowerInvariant();
        else if (now != null && l.StartsWith("size:")) long.TryParse(l.Substring(5).Trim(), out now.Size);
      }
      var good = new List<Wanted>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (Wanted w in all) {
        if (!w.Name.StartsWith("rof/") || w.Md5 == null || !Regex.IsMatch(w.Md5, "^[0-9a-f]{32}$") || w.Size < 1) continue;
        string rel = w.Name.Substring(4);
        if (Allowed(rel) && seen.Add(rel)) good.Add(new Wanted { Name = rel, Md5 = w.Md5, Size = w.Size });
      }
      if (good.Count == 0) throw new PatchProblem("The list of the extra files could not be read.");
      return good;
    }

    // fingerprints of files that have not changed since the last time, so that only the first check is slow
    Dictionary<string, string> cache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    void LoadCache() { try { foreach (string l in File.ReadLines(cacheFile)) { int i = l.IndexOf('|'); if (i == 32) cache[l.Substring(33)] = l.Substring(0, 32); } } catch (Exception) { } }
    void SaveCache() {
      try { Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)); var s = new StringBuilder(); lock (cache) foreach (var x in cache) s.Append(x.Value).Append('|').Append(x.Key).Append('\n'); File.WriteAllText(cacheFile, s.ToString()); } catch (Exception) { }
    }
    bool IsRight(string file, Wanted w) {
      var f = new FileInfo(file);
      if (!f.Exists || f.Length != w.Size) return false;
      string key = f.Length + "|" + f.LastWriteTimeUtc.Ticks + "|" + f.FullName, md5;
      lock (cache) if (cache.TryGetValue(key, out md5)) return md5 == w.Md5;
      try { md5 = Patcher.Md5(file); } catch (IOException) { return false; }
      lock (cache) cache[key] = md5;
      return md5 == w.Md5;
    }

    HttpWebResponse Ask(string what) {
      var q = (HttpWebRequest)WebRequest.Create(address + Uri.EscapeDataString(what).Replace("%2F", "/"));
      q.UserAgent = "LegacyUnboundPatcher/1.1"; q.Timeout = 30000; q.ReadWriteTimeout = 30000; q.AllowAutoRedirect = false;
      var a = (HttpWebResponse)q.GetResponse();
      if (a.StatusCode != HttpStatusCode.OK) { a.Close(); throw new WebException("answer " + (int)a.StatusCode); }
      return a;
    }
    string GetList() {
      using (var a = Ask(ListName)) using (var s = a.GetResponseStream()) using (var m = new MemoryStream()) {
        var b = new byte[65536]; int k;
        while ((k = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, k); if (m.Length > 32 * 1024 * 1024) throw new PatchProblem("The list of the extra files could not be read."); }
        return Encoding.UTF8.GetString(m.ToArray());
      }
    }
    bool Fetch(Wanted w, string to, Action<int> came) {
      string part = to + ".lu-part";
      Directory.CreateDirectory(Path.GetDirectoryName(to));
      try {
        for (int round = 1; ; round++) {
          long n = 0; Exception why = null; bool right = false;
          try {
            using (var a = Ask("rof/" + w.Name)) using (var s = a.GetResponseStream()) using (var md5 = MD5.Create()) {
              using (var o = File.Create(part)) {
                var b = new byte[81920]; int k;
                while ((k = s.Read(b, 0, b.Length)) > 0) {
                  if (Stop) return false;
                  n += k; came(k); if (n > w.Size) break;
                  o.Write(b, 0, k); md5.TransformBlock(b, 0, k, null, 0);
                }
              }
              md5.TransformFinalBlock(new byte[0], 0, 0);
              right = n == w.Size && BitConverter.ToString(md5.Hash).Replace("-", "").ToLowerInvariant() == w.Md5;
            }
          } catch (WebException e) { why = e; } catch (IOException e) { why = e; }
          if (right) { if (File.Exists(to)) File.Replace(part, to, null); else File.Move(part, to); return true; }
          came((int)-n);
          if (round == 3) throw new PatchProblem("An extra file did not arrive whole (" + w.Name + ").", why);
          Thread.Sleep(500 * round);
        }
      } finally { try { if (File.Exists(part)) File.Delete(part); } catch (Exception) { } }
    }

    static string Size(long n) { return n >= 1L << 30 ? (n / (double)(1L << 30)).ToString("0.0") + " GB" : Math.Max(1, n >> 20) + " MB"; }
    static HashSet<string> ReadOurs(string place) {
      var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string f = Path.Combine(Path.GetDirectoryName(place), Ours);
      if (File.Exists(f)) foreach (string l in File.ReadLines(f)) if (Allowed(l)) h.Add(l);
      return h;
    }
    static void SaveOurs(string place, HashSet<string> h) { var l = new List<string>(h); l.Sort(StringComparer.OrdinalIgnoreCase); File.WriteAllLines(Path.Combine(Path.GetDirectoryName(place), Ours), l.ToArray()); }
    static string At(string folder, string rel) { return Path.Combine(folder, rel.Replace('/', '\\')); }

    class Job { public Wanted W; public string Place; }

    /// The answer is how many files came. What has come stays when it is stopped, and the next time goes on from there.
    public int Run(string hailstone) {
      string game = GameFolder(hailstone);
      if (game == null || !Directory.Exists(game)) throw new PatchProblem("Hailstone does not know your EverQuest folder yet. Start Hailstone once, pick the folder there, close it, then press Check again.");
      if (!File.Exists(Path.Combine(game, "eqgame.exe"))) throw new PatchProblem("The EverQuest folder that Hailstone uses has no eqgame.exe in it. The extra files need a whole RoF2 client.");
      List<string> places = Patcher.AssetFolders(hailstone);
      try {
        Say("Asking for the list of the extra files...", 0);
        List<Wanted> list = ReadList(GetList());
        LoadCache();
        // compare with the player's own files, four at a time
        long all = 0, done = 0; foreach (Wanted w in list) all += w.Size;
        var lacks = new bool[list.Count]; int next = -1;
        EachOnFour(delegate {
          int i;
          while (!Stop && (i = Interlocked.Increment(ref next)) < list.Count) {
            Wanted w = list[i];
            lacks[i] = !IsRight(At(game, w.Name), w);
            // a zone that the client's own newer .eqg would hide: Hailstone takes the old one when it lies in the server's folder
            if (!lacks[i] && w.Name.IndexOf('/') < 0 && IsOldZone(w.Name) && File.Exists(Path.Combine(game, Path.ChangeExtension(w.Name, ".eqg")))) lacks[i] = true;
            Say("Checking your game files... (slow only the first time)", (double)Interlocked.Add(ref done, w.Size) / all);
          }
        });
        if (Stop) { SaveCache(); return 0; }
        long lack = 0; for (int i = 0; i < list.Count; i++) if (lacks[i]) lack += list[i].Size;
        if (lack > Most) { SaveCache(); throw new PatchProblem("Your EverQuest folder is not a whole RoF2 client: " + Size(lack) + " differ. The patcher brings the server's extra files, not the game itself."); }

        var jobs = new List<Job>(); long need = 0;
        var ours = new Dictionary<string, HashSet<string>>();
        foreach (string p in places) {
          HashSet<string> mine = ours[p] = ReadOurs(p), wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
          for (int i = 0; i < list.Count; i++) {
            if (!lacks[i]) continue;
            wanted.Add(list[i].Name); string to = At(p, list[i].Name);
            if (IsRight(to, list[i])) continue;
            if (File.Exists(to) && !mine.Contains(list[i].Name)) continue;   // the player put another one there by hand: it stays
            jobs.Add(new Job { W = list[i], Place = p }); need += list[i].Size;
          }
          foreach (string old in new List<string>(mine)) if (!wanted.Contains(old)) { try { if (!IsRunning(hailstone)) { File.Delete(At(p, old)); mine.Remove(old); } } catch (IOException) { } catch (UnauthorizedAccessException) { } }
          if (Directory.Exists(Path.GetDirectoryName(p))) SaveOurs(p, mine);
        }
        SaveCache();
        if (jobs.Count == 0) return 0;
        if (IsRunning(hailstone)) throw new PatchProblem("There are new extra files (" + Size(need) + "), but Hailstone is open. Close it, then press Check again.");
        long free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(hailstone))).AvailableFreeSpace;
        if (free < need + (200L << 20)) throw new PatchProblem("The extra files need " + Size(need) + ", but there is only " + Size(free) + " free on that disk.");

        long came = 0; int got = 0; next = -1; Exception bad = null;
        try {
          EachOnFour(delegate {
            int i;
            while (!Stop && bad == null && (i = Interlocked.Increment(ref next)) < jobs.Count) {
              Job j = jobs[i];
              lock (ours) ours[j.Place].Add(j.W.Name);
              try { if (Fetch(j.W, At(j.Place, j.W.Name), delegate(int k) { long n = Interlocked.Add(ref came, k); Say("Downloading the extra files: " + Size(n) + " of " + Size(need), (double)n / need); })) Interlocked.Increment(ref got); }
              catch (Exception e) { bad = e; }
            }
          });
        } finally { foreach (string p in places) SaveOurs(p, new HashSet<string>(Existing(p, ours[p]), StringComparer.OrdinalIgnoreCase)); }
        if (bad is PatchProblem) throw new PatchProblem(bad.Message + " What has come stays. Press Check again to go on.", bad);
        if (bad != null) throw new PatchProblem("The extra files could not all be saved: " + bad.Message + " Press Check again to go on.", bad);
        return got;
      }
      catch (WebException e) { throw new PatchProblem("The extra files could not be checked, because their server did not answer. You can still play, and try again later.", e); }
      catch (UnauthorizedAccessException e) { throw new PatchProblem("Windows does not let the patcher write into the Hailstone folder. Move Hailstone out of protected folders such as Program Files, then try again.", e); }
      catch (IOException e) { throw new PatchProblem("The extra files could not be saved, or the download broke off. Press Check again to go on.", e); }
    }

    static List<string> Existing(string place, HashSet<string> names) { var l = new List<string>(); foreach (string n in names) if (File.Exists(At(place, n))) l.Add(n); return l; }
    static bool IsOldZone(string name) { return Array.IndexOf(new[] { "arena.s3d", "bazaar.s3d", "highpasshold.s3d", "lavastorm.s3d", "nektulos.s3d" }, name.ToLowerInvariant()) >= 0; }
    static void EachOnFour(Action work) {
      Exception bad = null; var t = new Thread[4];
      for (int i = 0; i < 4; i++) { t[i] = new Thread(delegate() { try { work(); } catch (Exception e) { bad = e; } }); t[i].IsBackground = true; t[i].Start(); }
      foreach (Thread x in t) x.Join();
      if (bad != null) throw bad;
    }
  }
}
