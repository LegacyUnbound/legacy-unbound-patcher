// The patcher's window: it checks as soon as it opens; Play starts Hailstone.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Legacy Unbound Patcher")]
[assembly: AssemblyProduct("Legacy Unbound Patcher")]
[assembly: AssemblyDescription("Keeps Hailstone's files for the Legacy Unbound server up to date")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace LegacyUnbound {
  public class MainWindow : Form {
    static readonly Color Night = Color.FromArgb(16, 20, 32), Panel = Color.FromArgb(27, 33, 50), Gold = Color.FromArgb(226, 190, 104), Ink = Color.FromArgb(228, 230, 238), Dim = Color.FromArgb(150, 156, 176), Red = Color.FromArgb(240, 128, 112);
    readonly string address, extrasAddress, remember;
    string folder;
    double far; bool busy, leave; Extras extras;
    readonly Label words = new Label(), where = new Label();
    readonly Button play = new Button(), again = new Button(), change = new Button();
    public event Action Finished = delegate { };
    public string Words { get { return words.Text; } }
    public bool CanPlay { get { return play.Enabled; } }

    public MainWindow(string address, string extrasAddress, string remember, string beside) {
      this.address = address; this.extrasAddress = extrasAddress; this.remember = remember;
      AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
      Text = "Legacy Unbound Patcher"; ClientSize = new Size(520, 300); BackColor = Night; ForeColor = Ink; Font = new Font("Segoe UI", 9.75f);
      FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; DoubleBuffered = true;
      try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
      Put(new Label { Text = "Legacy Unbound", Font = new Font("Georgia", 22f), ForeColor = Gold, TextAlign = ContentAlignment.MiddleCenter }, 0, 18, 520, 44);
      words.TextAlign = ContentAlignment.MiddleCenter; words.UseMnemonic = false; Put(words, 24, 70, 472, 78);
      where.ForeColor = Dim; where.TextAlign = ContentAlignment.MiddleCenter; where.AutoEllipsis = true; where.UseMnemonic = false; Put(where, 24, 188, 472, 22);
      Style(play, "Play", 24, 228, 200, 46, Gold, Night); play.Font = new Font("Segoe UI Semibold", 12f); play.Click += delegate { Play(); };
      Style(again, "Check again", 240, 228, 120, 46, Panel, Ink); again.Click += delegate { Check(); };
      Style(change, "Change folder", 376, 228, 120, 46, Panel, Ink); change.Click += delegate { if (extras != null) { extras.Stop = true; change.Enabled = false; } else Pick(); };
      AcceptButton = play;
      folder = Patcher.IsHailstone(beside) ? beside : Remembered();
      Shown += delegate { if (folder == null) { Show("Welcome. Press Choose folder and pick the folder that has hailstone.exe in it.", 0, Ink); Buttons(); } else Check(); };
      FormClosing += delegate(object s, FormClosingEventArgs e) { if (busy && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; leave = true; if (extras != null) extras.Stop = true; words.Text = "One moment, closing..."; } };
    }
    void Put(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); c.BackColor = Color.Transparent; Controls.Add(c); }
    void Style(Button b, string text, int x, int y, int w, int h, Color back, Color ink) {
      Put(b, x, y, w, h); b.Text = text; b.BackColor = back; b.ForeColor = ink; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Gold; b.FlatAppearance.BorderSize = 1;
      b.EnabledChanged += delegate { b.BackColor = b.Enabled ? back : Panel; b.FlatAppearance.BorderColor = b.Enabled ? Gold : Color.FromArgb(64, 70, 90); };
      b.Paint += delegate(object o, PaintEventArgs e) {   // (Windows writes on a button that is off in a colour that cannot be read here)
        if (b.Enabled) return;
        using (var p = new SolidBrush(Panel)) e.Graphics.FillRectangle(p, 2, 2, b.Width - 4, b.Height - 4);
        TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Color.FromArgb(104, 110, 130), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
      };
      b.Enabled = false;
    }
    protected override void OnPaint(PaintEventArgs e) {
      base.OnPaint(e);
      float k = ClientSize.Width / 520f;
      var bar = new RectangleF(24 * k, 158 * k, 472 * k, 16 * k);
      using (var b = new SolidBrush(Panel)) e.Graphics.FillRectangle(b, bar);
      if (far > 0) using (var b = new SolidBrush(Gold)) e.Graphics.FillRectangle(b, bar.X, bar.Y, (float)(bar.Width * Math.Min(1, far)), bar.Height);
      using (var p = new Pen(Color.FromArgb(110, 92, 52))) e.Graphics.DrawRectangle(p, bar.X, bar.Y, bar.Width, bar.Height);
    }

    string Remembered() {
      try { string f = File.ReadAllText(remember).Trim(); return Patcher.IsHailstone(f) ? f : null; } catch (Exception) { return null; }
    }
    void Show(string text, double how, Color c) { words.Text = text; words.ForeColor = c; far = how; Invalidate(); }
    void Buttons() {
      play.Enabled = !busy && folder != null; again.Enabled = !busy && folder != null; change.Enabled = !busy || extras != null;
      change.Text = extras != null ? "Stop" : folder == null ? "Choose folder" : "Change folder"; where.Text = folder == null ? "" : "Hailstone: " + folder;
    }

    void Check() {
      if (busy || folder == null) return;
      busy = true; Buttons(); Show("Checking...", 0, Ink);
      string to = folder; int last = 0;
      var p = new Patcher(address);
      Action<string, double> say = delegate(string s, double f) {   // (no more than about thirty times a second)
        int now = Environment.TickCount; if (f > 0 && f < 1 && now - last >= 0 && now - last < 33) return; last = now;
        try { BeginInvoke((Action)delegate { if (!leave) Show(s, f, Ink); }); } catch (InvalidOperationException) { }
      };
      p.Say = say;
      var x = new Extras(extrasAddress, Path.Combine(Path.GetDirectoryName(remember), "checked-files.txt")); x.Say = say;
      var t = new Thread(delegate() {
        string bad = null, good = null;
        try {
          int n = p.Run(to);
          Invoke((Action)delegate { if (leave) x.Stop = true; extras = x; Buttons(); });
          n += x.Run(to);
          good = x.Stop ? "Stopped. What has come stays, and Check again goes on from there." : n == 0 ? "Everything is up to date. You are ready to play." : (n == 1 ? "One file was updated." : n + " files were updated.") + " You are ready to play.";
        }
        catch (PatchProblem e) { bad = e.Message; }
        catch (Exception e) { bad = "Something went wrong: " + e.Message + ""; }
        try { BeginInvoke((Action)delegate { bool stopped = x.Stop; busy = false; extras = null; if (bad != null) Show(bad, 0, Red); else Show(good, stopped ? 0 : 1, Ink); Buttons(); Finished(); if (leave) Close(); }); } catch (InvalidOperationException) { }
      });
      t.IsBackground = true; t.Start();
    }
    void Pick() {
      using (var d = new FolderBrowserDialog { Description = "Pick the folder that has hailstone.exe in it.", ShowNewFolderButton = false, SelectedPath = folder ?? "" }) {
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (!Patcher.IsHailstone(d.SelectedPath)) { MessageBox.Show(this, "There is no hailstone.exe in that folder.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        folder = d.SelectedPath;
        try { Directory.CreateDirectory(Path.GetDirectoryName(remember)); File.WriteAllText(remember, folder); } catch (Exception) { }
      }
      Buttons(); Check();
    }
    void Play() {
      try { Process.Start(new ProcessStartInfo(Path.Combine(folder, "hailstone.exe")) { WorkingDirectory = folder, UseShellExecute = true }); Close(); }
      catch (Exception e) { Show("Hailstone could not be started: " + e.Message, 0, Red); }
    }
  }

  static class Program {
    [STAThread] static void Main() {
      bool first;
      using (new Mutex(true, "LegacyUnboundPatcher", out first)) {
        if (!first) return;
        ServicePointManager.DefaultConnectionLimit = 8; ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2, which old .NET versions do not offer by themselves
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        string remember = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Legacy Unbound Patcher", "folder.txt");
        Application.Run(new MainWindow(Patcher.Address, Extras.Address, remember, Path.GetDirectoryName(Application.ExecutablePath)));
      }
    }
  }
}
