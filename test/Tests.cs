// Tests.exe <scratch folder>: the patcher against a stand-in server on this computer, and once against the real one. No Hailstone is touched.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using LegacyUnbound;

static class Tests {
  static int bad, n;
  static void Ok(bool good, string what) { n++; if (!good) bad++; Console.WriteLine((good ? "ok   " : "FAIL ") + what); }
  static Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
  static List<string> asked = new List<string>();
  static string mode = "";   // cut, wrong, long, down, badlist, redirect
  static string root, url, extra;
  static Dictionary<string, byte[]> more = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);   // the stand-in for the official patch server
  static int moreAsked;
  static void Serve2(HttpListener l) {
    while (true) {
      HttpListenerContext c; try { c = l.GetContext(); } catch (Exception) { return; }
      ThreadPool.QueueUserWorkItem(delegate { try {
        string p = Uri.UnescapeDataString(c.Request.RawUrl).Substring(6); byte[] b;
        if (mode == "nolist") { c.Response.StatusCode = 503; c.Response.Close(); return; }
        if (p == "filelist_rof.yml") {
          var s = new StringBuilder("version: 1\ndownloadprefix: http://evil.example/\ndeletes:\n- name: rof/arena.eqg\ndownloads:\n");
          lock (more) foreach (var f in more) s.Append("- name: rof/" + f.Key + "\n  md5: " + Md5(f.Value) + "\n  date: \"20261228\"\n  size: " + f.Value.Length + "\n");
          b = Encoding.UTF8.GetBytes(s.ToString());
        } else { Interlocked.Increment(ref moreAsked); lock (more) b = more[p.Substring(4)]; if (mode == "badextra" && p.EndsWith("new.s3d")) { b = (byte[])b.Clone(); b[0] ^= 1; } if (mode == "slow") Thread.Sleep(300); }
        c.Response.ContentLength64 = b.Length; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close();
      } catch (Exception) { c.Response.Abort(); } });
    }
  }
  static string EqFolder(string g) {   // an EverQuest folder that lacks some, has one in an old version, and has the newer arena
    string q = Path.Combine(g, "eq"); Directory.CreateDirectory(Path.Combine(q, "Resources")); File.WriteAllText(Path.Combine(q, "eqgame.exe"), "x"); File.WriteAllText(Path.Combine(q, "arena.eqg"), "newer");
    foreach (string s in new[] { "same.s3d", "arena.s3d", "Resources/BaseData.txt" }) File.WriteAllBytes(Path.Combine(q, s.Replace('/', '\\')), more[s]);
    File.WriteAllText(Path.Combine(q, "other.s3d"), "an old version"); File.WriteAllText(Path.Combine(g, "hailstone.ini"), "volume=3\nassets.path=" + q + "\nassets.recent=" + q + "\n"); return q;
  }
  static int RunX(string g, out string said, bool running, long most, string cache) {
    var x = new Extras(extra, cache); x.IsRunning = delegate { return running; }; if (most > 0) x.Most = most; said = null;
    try { return x.Run(g); } catch (PatchProblem e) { said = e.Message; return -1; }
  }
  static string Snap(string d) { var s = new StringBuilder(); var l = new List<string>(Directory.GetFiles(d, "*", SearchOption.AllDirectories)); l.Sort(); foreach (string f in l) s.Append(f + Md5(File.ReadAllBytes(f)) + File.GetLastWriteTimeUtc(f).Ticks); return s.ToString(); }
  static bool Has(string g, string f) { string p = Path.Combine(g, "servers", "s0", "assets", f.Replace('/', '\\')); return File.Exists(p) && Md5(File.ReadAllBytes(p)) == Md5(more[f]); }
  static void ExtraTests() {
    string s, cache = Path.Combine(root, "cache.txt"); int seed = 50;
    foreach (string n in new[] { "same.s3d", "arena.s3d", "Resources/BaseData.txt", "other.s3d", "new.s3d", "sounds/a b/c#1.mp3", "maps/x_1.txt" }) more[n] = Data(200000 + seed, seed++);
    foreach (string n in new[] { "eqgame.exe", "dinput8.dll", "spells_us.txt", "Resources/dbstr_us.txt", "eqclient.ini", "LegendsOfNorrath/cards.dat", "../out.txt", "a/../../out.txt", "c:/out.txt", "maps/..\\..\\out.txt", "eqhost.txt", "nms_web/a.txt" }) more[n] = Data(3000, seed++);
    string g = Game("extra", Other, Ours); Directory.Delete(Path.Combine(g, "servers", "s0"), true); Directory.Move(Path.Combine(g, "servers", "s1"), Path.Combine(g, "servers", "s0")); string q = EqFolder(g), before = Snap(q);
    Ok(RunX(g, out s, true, 0, cache) == -1 && s.Contains("Hailstone is open") && moreAsked == 0, "extras: Hailstone open: asks to close it. " + s);
    int r = RunX(g, out s, false, 0, cache); int files = Directory.GetFiles(Path.Combine(g, "servers", "s0", "assets"), "*", SearchOption.AllDirectories).Length;
    Ok(r == 5 && files == 5 && Has(g, "other.s3d") && Has(g, "new.s3d") && Has(g, "sounds/a b/c#1.mp3") && Has(g, "maps/x_1.txt"), "extras: only what is missing or different comes (" + r + ", " + files + ") " + s);
    Ok(Has(g, "arena.s3d"), "extras: the old arena goes beside the newer one"); Ok(Snap(q) == before, "extras: the EverQuest folder is untouched");
    Ok(Directory.GetFiles(root, "out.txt", SearchOption.AllDirectories).Length == 0 && moreAsked == 5, "extras: no programs, settings or paths that lead outside are even asked for");
    moreAsked = 0; Ok(RunX(g, out s, true, 0, cache) == 0 && moreAsked == 0, "extras: the second time nothing is fetched, also with Hailstone open");
    string at = Path.Combine(g, "servers", "s0", "assets"); File.WriteAllText(Path.Combine(at, "new.s3d"), "broken"); Ok(RunX(g, out s, false, 0, cache) == 1 && Has(g, "new.s3d"), "extras: a broken one is mended");
    lock (more) more["other.s3d"] = File.ReadAllBytes(Path.Combine(q, "other.s3d")); Ok(RunX(g, out s, false, 0, cache) == 0 && !File.Exists(Path.Combine(at, "other.s3d")), "extras: one that is no longer needed goes away again");
    File.WriteAllText(Path.Combine(at, "hand.s3d"), "by hand"); lock (more) more["hand.s3d"] = Data(5000, 99); Ok(RunX(g, out s, false, 0, cache) == 0 && File.ReadAllText(Path.Combine(at, "hand.s3d")) == "by hand", "extras: a file the player put there by hand stays"); lock (more) more.Remove("hand.s3d"); File.Delete(Path.Combine(at, "hand.s3d"));
    mode = "badextra"; lock (more) more["new.s3d"] = Data(210000, 98); byte[] had = File.ReadAllBytes(Path.Combine(at, "new.s3d")); Ok(RunX(g, out s, false, 0, cache) == -1 && Md5(File.ReadAllBytes(Path.Combine(at, "new.s3d"))) == Md5(had) && Clean(g), "extras: damaged on the way: the old one stays. " + s);
    mode = "nolist"; Ok(RunX(g, out s, false, 0, cache) == -1 && s.Contains("still play"), "extras: their server down: " + s); mode = "";
    Ok(RunX(g, out s, false, 1000, cache) == -1 && s.Contains("not a whole RoF2"), "extras: too much missing: this is no way to get the game. " + s);
    File.Delete(Path.Combine(q, "eqgame.exe")); Ok(RunX(g, out s, false, 0, cache) == -1 && s.Contains("eqgame.exe"), "extras: no client: " + s); File.WriteAllText(Path.Combine(q, "eqgame.exe"), "x");
    Ok(RunX(Game("noini", Ours), out s, false, 0, cache) == -1 && s.Contains("Start Hailstone once"), "extras: folder not picked yet: " + s);
    mode = "slow"; lock (more) for (int i = 0; i < 40; i++) more["many" + i + ".s3d"] = Data(4000, 200 + i); var x = new Extras(extra, cache); x.IsRunning = delegate { return false; }; x.Say = delegate(string w, double f) { if (f > 0.05 && w.StartsWith("Down")) x.Stop = true; }; r = x.Run(g); int part = Directory.GetFiles(at, "many*").Length; mode = "";
    Ok(r < 40 && part < 40 && Clean(g), "extras: Stop stops (" + part + " of 40 there)"); Ok(RunX(g, out s, false, 0, cache) == 41 - r && Directory.GetFiles(at, "many*").Length == 40, "extras: and the next time goes on from there");
    s = Picture(Path.Combine(root, "extra.png"), url, g, Path.Combine(root, "w", "folder.txt")); Ok(s.Contains("files were updated") && s.EndsWith("[Play]"), "extras: in the window: " + s);
    s = Picture(Path.Combine(root, "extra2.png"), url, g, Path.Combine(root, "w", "folder.txt")); Ok(s.Contains("Everything is up to date"), "extras: in the window again: " + s);
  }
  static string Md5(byte[] b) { using (var m = MD5.Create()) return BitConverter.ToString(m.ComputeHash(b)).Replace("-", "").ToLower(); }
  static byte[] Data(int size, int seed) { var b = new byte[size]; new Random(seed).NextBytes(b); return b; }

  static void Serve(HttpListener l) {
    while (true) {
      HttpListenerContext c; try { c = l.GetContext(); } catch (Exception) { return; }
      try {
        string p = c.Request.Url.AbsolutePath.Substring(7); lock (asked) asked.Add(p);
        byte[] b;
        if (mode == "down") { c.Response.StatusCode = 503; c.Response.Close(); continue; }
        if (mode == "redirect" && p != "") { c.Response.Redirect("http://localhost:1/other"); c.Response.Close(); continue; }
        if (p == "") {
          var s = new StringBuilder("version: 1\ndownloadprefix: http://evil.example/\ndeletes: [\"hailstone.exe\"]\ndownloads:\n");
          foreach (var f in files) s.Append("- name: \"rof/" + f.Key + "\"\n  md5: " + Md5(f.Value) + "\n  date: \"20261231\"\n  size: " + f.Value.Length + "\n");
          b = Encoding.UTF8.GetBytes(mode == "badlist" ? "<html>sorry</html>" : s.ToString());
        } else b = files[p.Substring(4)];
        if (p != "" && mode == "wrong") { b = (byte[])b.Clone(); b[b.Length / 2] ^= 1; }
        if (p != "" && mode == "long") Array.Resize(ref b, b.Length + 5000);
        if (p == "rof/spells_us.txt" && mode == "cut") { c.Response.ContentLength64 = b.Length; c.Response.OutputStream.Write(b, 0, b.Length / 2); c.Response.OutputStream.Flush(); c.Response.Abort(); continue; }
        c.Response.ContentLength64 = b.Length; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close();
      } catch (Exception) { }
    }
  }
  static string Game(string name, params string[] inis) {   // a folder that looks like Hailstone's
    string d = Path.Combine(root, name); if (Directory.Exists(d)) Directory.Delete(d, true);
    Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "hailstone.exe"), "not a program");
    if (name == "window" || name == "real" || name == "play") { Directory.CreateDirectory(Path.Combine(d, "eq")); File.WriteAllText(Path.Combine(d, "eq", "eqgame.exe"), "x"); File.WriteAllBytes(Path.Combine(d, "eq", "one.s3d"), more["one.s3d"]); File.WriteAllText(Path.Combine(d, "hailstone.ini"), "assets.path=" + Path.Combine(d, "eq") + "\n"); }
    for (int i = 0; i < inis.Length; i++) { Directory.CreateDirectory(Path.Combine(d, "servers", "s" + i)); File.WriteAllText(Path.Combine(d, "servers", "s" + i, "server.ini"), inis[i]); }
    return d;
  }
  const string Ours = "[Server]\nname=Legacy Unbound\nhost=eq-emulator.com\n[Account:somebody]\nsave_password=1\n", Other = "[Server]\nname=eq-emulator.com\n[Account:a]\nworld=Another World\n", ByWorld = "[Server]\nname=mine\n[Account:a]\nworld=Legacy Unbound [Glyph]\n";
  static int Run(string g, out string said) { return Run(g, out said, false); }
  static int Run(string g, out string said, bool running) {
    var p = new Patcher(url); p.IsRunning = delegate { return running; }; said = null;
    try { return p.Run(g); } catch (PatchProblem e) { said = e.Message; return -1; }
  }
  static bool Same(string g, string s, string f) { string p = Path.Combine(g, "servers", s, "assets", f); return File.Exists(p) && Md5(File.ReadAllBytes(p)) == Md5(files[f]); }
  static bool Clean(string g) { return Directory.GetFiles(g, "*.lu-part", SearchOption.AllDirectories).Length == 0; }

  static string Picture(string file, string address, string beside, string remember) {
    string words = null;
    var t = new Thread(delegate() {
      var w = new MainWindow(address, extra, remember, beside); w.ShowInTaskbar = false; w.StartPosition = FormStartPosition.Manual; w.Location = new Point(-3000, -3000);
      Action shot = delegate { words = w.Words + (w.CanPlay ? " [Play]" : ""); w.Refresh(); using (var b = new Bitmap(w.Width, w.Height)) { w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height)); b.Save(file); } w.Close(); };
      w.Finished += shot; w.Shown += delegate { if (w.Words.StartsWith("Welcome")) shot(); };
      Application.Run(w);
    });
    t.SetApartmentState(ApartmentState.STA); t.Start(); if (!t.Join(60000)) return "TIMED OUT";
    return words;
  }

  static int Main(string[] a) {
    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
    root = Path.Combine(a[0], "patcher-test"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
    var l = new HttpListener(); int port = 0;
    for (port = 47311; ; port++) { try { l.Prefixes.Clear(); l.Prefixes.Add("http://localhost:" + port + "/"); l.Start(); break; } catch (HttpListenerException) { l = new HttpListener(); if (port > 47330) throw; } }
    url = "http://localhost:" + port + "/patch/"; var st = new Thread(delegate() { Serve(l); }); st.IsBackground = true; st.Start();
    files["dbstr_us.txt"] = Data(300000, 1); files["spells_us.txt"] = Data(900000, 2); files["dinput8.dll"] = Data(5000, 3); string s;

    var l2 = new HttpListener(); for (port = 47341; ; port++) { try { l2.Prefixes.Clear(); l2.Prefixes.Add("http://localhost:" + port + "/"); l2.Start(); break; } catch (HttpListenerException) { l2 = new HttpListener(); if (port > 47360) throw; } }
    extra = "http://localhost:" + port + "/live/"; var st2 = new Thread(delegate() { Serve2(l2); }); st2.IsBackground = true; st2.Start(); ServicePointManager.DefaultConnectionLimit = 8;
    ExtraTests(); lock (more) { more.Clear(); more["one.s3d"] = Data(100, 7); } port = new Uri(url).Port;

    string g = Game("first", Other, Ours, ByWorld);
    Ok(Run(g, out s) == 4 && Same(g, "s1", "dbstr_us.txt") && Same(g, "s1", "spells_us.txt") && Same(g, "s2", "spells_us.txt"), "a new player gets both files, in each Legacy Unbound entry");
    Ok(!Directory.Exists(Path.Combine(g, "servers", "s0", "assets")), "the other server is left alone");
    Ok(!asked.Contains("rof/dinput8.dll") && Directory.GetFiles(g, "*.dll", SearchOption.AllDirectories).Length == 0, "nothing but the two files is asked for");
    Ok(File.ReadAllText(Path.Combine(g, "servers", "s1", "server.ini")) == Ours && File.Exists(Path.Combine(g, "hailstone.exe")), "server.ini and the program are as they were");
    asked.Clear(); Ok(Run(g, out s) == 0 && asked.Count == 1, "up to date: only the list is asked for");
    Ok(Run(g, out s, true) == 0, "up to date with Hailstone open: no complaint");

    g = Game("update", Ours); Run(g, out s); byte[] old = files["spells_us.txt"]; files["spells_us.txt"] = Data(910000, 4); asked.Clear();
    Ok(Run(g, out s, true) == -1 && s.Contains("Hailstone is open") && asked.Count == 1, "new files with Hailstone open: asks to close it");
    foreach (string m in new[] { "cut", "wrong", "long", "down", "badlist", "redirect" }) {
      mode = m; int r = Run(g, out s); byte[] have = File.ReadAllBytes(Path.Combine(g, "servers", "s0", "assets", "spells_us.txt"));
      Ok(r == -1 && s != null && Md5(have) == Md5(old) && Clean(g), "server trouble (" + m + "): the old file stays. " + s);
    }
    mode = ""; asked.Clear(); Ok(Run(g, out s) == 1 && Same(g, "s0", "spells_us.txt") && !asked.Contains("rof/dbstr_us.txt") && Clean(g), "then the update: only the file that changed");
    File.WriteAllText(Path.Combine(g, "servers", "s0", "assets", "dbstr_us.txt"), "broken"); Ok(Run(g, out s) == 1 && Same(g, "s0", "dbstr_us.txt"), "a broken file is mended");
    string ro = Path.Combine(g, "servers", "s0", "assets", "spells_us.txt"); File.WriteAllText(ro, "x"); using (File.Open(ro, FileMode.Open, FileAccess.Read, FileShare.Read)) { Ok(Run(g, out s) == -1 && Clean(g), "a file in use: said, nothing left over. " + s); }
    Ok(Run(g, out s) == 1, "and mended the next time");

    Ok(Run(Game("none", Other), out s) == -1 && s.Contains("Add it"), "without the server: how to add it");
    Ok(Run(Path.Combine(root, "nowhere"), out s) == -1 && s.Contains("not found"), "without Hailstone: says so");
    url = "http://localhost:1/patch/"; Ok(Run(g, out s) == -1 && s.Contains("internet"), "no connection: says so"); url = "http://localhost:" + port + "/patch/";

    // the window (an EverQuest folder that has everything)
    more["one.s3d"] = Data(100, 7);
    string rem = Path.Combine(root, "folder.txt");
    s = Picture(Path.Combine(root, "welcome.png"), url, root, rem); Ok(s.StartsWith("Welcome") && !s.Contains("[Play]"), "window, first time: " + s);
    File.WriteAllText(rem, Game("window", Ours)); s = Picture(Path.Combine(root, "updated.png"), url, root, rem); Ok(s.Contains("2 files were updated") && s.EndsWith("[Play]"), "window, remembered folder: " + s);
    s = Picture(Path.Combine(root, "current.png"), url, Path.Combine(root, "window"), Path.Combine(root, "no.txt")); Ok(s.Contains("up to date") && s.EndsWith("[Play]"), "window, beside Hailstone: " + s);
    mode = "down"; s = Picture(Path.Combine(root, "down.png"), url, Path.Combine(root, "window"), rem); Ok(s.Contains("could not be reached") && s.EndsWith("[Play]"), "window, server down: can still play. " + s); mode = "";

    // Play, with a stand-in for hailstone.exe that notes where it was started
    g = Game("play", Ours); File.Copy(Path.Combine(a[0], "stub.exe"), Path.Combine(g, "hailstone.exe"), true); bool closed = false;
    var pt = new Thread(delegate() { var w = new MainWindow(url, extra, rem, g); w.StartPosition = FormStartPosition.Manual; w.Location = new Point(-3000, -3000); w.Finished += delegate { w.AcceptButton.PerformClick(); }; Application.Run(w); closed = true; });
    pt.SetApartmentState(ApartmentState.STA); pt.Start(); pt.Join(20000); string note = Path.Combine(g, "started.txt"); for (int i = 0; i < 50 && !File.Exists(note); i++) Thread.Sleep(100); Thread.Sleep(200);
    Ok(closed && File.Exists(note) && File.ReadAllText(note) == g, "Play starts Hailstone in its own folder and closes the patcher");

    // the real address, into an empty folder
    g = Game("real", Ours); var watch = System.Diagnostics.Stopwatch.StartNew(); s = Picture(Path.Combine(root, "real.png"), Patcher.Address, g, rem);
    string db = Path.Combine(g, "servers", "s0", "assets", "dbstr_us.txt"), sp = Path.Combine(g, "servers", "s0", "assets", "spells_us.txt");
    Ok(s.Contains("2 files were updated") && File.ReadAllText(db).Contains("The Tempest") && new FileInfo(sp).Length > 20000000, "the real server's files in " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s: " + s);
    l.Close(); Console.WriteLine("RESULT: " + (bad == 0 ? "PASS" : "FAIL") + ", " + n + " checks, " + bad + " failed"); return bad;
  }
}
