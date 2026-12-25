// --== SNIPPING-TOOL ==--
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnippingTool
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--task") return (args[1] == "on" ? Startup.MakeTask() : args[1] == "update" ? Startup.MakeUpdateTask() : Startup.DropTask()) ? 0 : 1;
            if (args.Contains("--update")) return UpdateNow();
            if (args.Length == 2 && args[0] == "--update-test") return UpdateTest(args[1]);
            if (args.Contains("--remove")) return Remove();
            if (args.Contains("--startup-on")) Startup.On = true;
            if (args.Contains("--startup-off")) Startup.On = false;
            if (Settings.Read().OverAdmin && !Startup.Admin && Startup.RunTask()) return 0;
            using (var one = new Mutex(false, @"Local\MerrickBro.Snipping-Tool"))
            {
                bool first;
                try { first = one.WaitOne(args.Contains("--again") ? 5000 : 0); }
                catch (AbandonedMutexException) { first = true; }
                catch (UnauthorizedAccessException) { first = false; }
                if (!first) { if (!args.Contains("--quiet")) Native.Signal(args.Contains("--settings")); return 0; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new App());
                one.ReleaseMutex();
            }
            return 0;
        }

        // -= Undo what the app set up for this user =-
        static int Remove()
        {
            Startup.On = false;
            if (Settings.Read().OverAdmin) Startup.DropTask();
            Startup.DropUpdateTask();
            try { Directory.Delete(Settings.Dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return 0;
        }

        // -= Run by the update task, which has the rights to install =-
        static int UpdateNow()
        {
            try
            {
                Task.Run(async () => { var r = await Updater.Check(Updater.Now); if (r != null) Updater.Install(await Updater.Fetch(r), true); }).Wait();
                return 0;
            }
            catch (AggregateException) { return 1; }
        }

        // -= Fetch the latest release as if this one were older =-
        static int UpdateTest(string note)
        {
            try
            {
                var got = Task.Run(async () => { var r = await Updater.Check(new Version(0, 0)); return r.Version + " " + await Updater.Fetch(r); }).Result;
                File.WriteAllText(note, "now=" + Updater.Now + " got=" + got);
                return 0;
            }
            catch (Exception x) { File.WriteAllText(note, x.ToString()); return 1; }
        }
    }

    // --== TRAY APP ==--
    class App : ApplicationContext
    {
        // --== VARIABLES ==--
        readonly Settings cfg = Settings.Read();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Hotkey hotkey = new Hotkey();
        readonly Listener ear;
        readonly System.Windows.Forms.Timer look = new System.Windows.Forms.Timer { Interval = 15000 };
        readonly ToolStripMenuItem updateItem;
        SnipScreen screen;
        Thumb thumb;
        SettingsWindow window;
        Release found;
        Version told;
        bool busy;
        int editing;

        class Listener : Form
        {
            readonly Action snip, settings;
            public Listener(Action a, Action b) { snip = a; settings = b; Text = Native.Listener; ShowInTaskbar = false; CreateHandle(); Native.Listen(Handle); }
            protected override void WndProc(ref Message m) { if (m.Msg == Native.SnipMessage) ((int)m.WParam == 1 ? settings : snip)(); else base.WndProc(ref m); }
        }

        public App()
        {
            ear = new Listener(Snip, OpenSettings);
            hotkey.PrintScreen = cfg.PrintScreen;
            hotkey.Pressed += () => ear.BeginInvoke((Action)Snip);
            hotkey.Key += k => ear.BeginInvoke((Action)(() => screen?.Hit(k)));

            var menu = new ContextMenuStrip { Renderer = new MenuLook(), ShowImageMargin = false, BackColor = Look.Back, Font = Look.Font(16 * Native.Scale(Screen.PrimaryScreen.Bounds.Location)) };
            void Add(string t, Action a) => menu.Items.Add(t, null, (s, e) => a());
            Add("SNIP", Snip);
            Add("SNIP IN 3 SECONDS", async () => { await Task.Delay(3000); Snip(); });
            menu.Items.Add(new ToolStripSeparator());
            Add("OPEN FOLDER", () => Folder(null));
            Add("SETTINGS", OpenSettings);
            Add("CHECK FOR UPDATE", ClickUpdate);
            updateItem = (ToolStripMenuItem)menu.Items[menu.Items.Count - 1];
            menu.Items.Add(new ToolStripSeparator());
            Add("EXIT", ExitThread);

            tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.Text = "Snipping-Tool";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Snip(); };
            tray.BalloonTipClicked += (s, e) => OpenSettings();
            tray.Visible = true;

            look.Tick += async (s, e) => { look.Interval = 3 * 3600 * 1000; await Auto(); };
            look.Start();
        }

        // --== SNIP ==--
        void Snip()
        {
            if (screen != null) return;
            thumb?.Close();
            var area = SystemInformation.VirtualScreen;
            var before = Native.GetForegroundWindow();
            var home = Screen.FromPoint(Cursor.Position).Bounds;
            try { screen = new SnipScreen(Native.Grab(area), area, Native.Windows(), Screen.AllScreens.Select(x => x.Bounds), home, Native.Scale(home.Location), cfg.Mode); }
            catch (System.ComponentModel.Win32Exception) { tray.ShowBalloonTip(4000, "Snipping-Tool", "Windows would not let the screen be copied.", ToolTipIcon.Warning); return; }
            screen.FormClosed += async (s, e) =>
            {
                var done = screen;
                screen = null;
                hotkey.Snipping = false;
                if (cfg.Mode != done.Mode) { cfg.Mode = done.Mode; cfg.Write(); }
                Native.Front(before);
                if (done.Snip != null) await Keep(done.Snip, done.Where);
            };
            hotkey.Snipping = true;
            screen.Show();
        }

        // -= Clipboard, folder, thumbnail =-
        async Task Keep(Bitmap snip, Point at)
        {
            var png = await Task.Run(() => Store.Png(snip));
            var note = Store.Copy(snip, png) ? "COPIED  " + snip.Width + " x " + snip.Height : "CLIPBOARD IS BUSY";
            string file = null;
            if (cfg.Save)
                try { var dir = cfg.Target; file = await Task.Run(() => Store.Save(png, dir)); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException) { note = "COULD NOT SAVE TO THE FOLDER"; }
            if (!cfg.Thumbnail && note.StartsWith("COPIED")) { snip.Dispose(); return; }
            var work = Screen.FromPoint(at).WorkingArea;
            var scale = Native.Scale(at);
            thumb?.Close();
            var t = thumb = new Thumb(snip, note, work, scale, file == null ? (Action)null : () => Folder(file));
            var kept = false;
            t.Edit += () =>
            {
                if (kept) return;
                kept = true;
                var e = new Editor(snip, file, work, scale) { Icon = tray.Icon };
                editing++;
                e.FormClosed += (s, x) => { editing--; e.Dispose(); };
                e.Show();
                Native.Front(e.Handle);
                t.Close();
            };
            t.FormClosed += (s, e) => { if (thumb == t) thumb = null; if (!kept) snip.Dispose(); t.Dispose(); };
            t.Show();
        }

        void Folder(string file)
        {
            if (file != null && File.Exists(file)) { Process.Start("explorer.exe", "/select,\"" + file + "\""); return; }
            try { Directory.CreateDirectory(cfg.Target); Process.Start("explorer.exe", "\"" + cfg.Target + "\""); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        // --== SETTINGS ==--
        void OpenSettings()
        {
            if (window != null) { Native.Front(window.Handle); return; }
            var at = Screen.FromPoint(Cursor.Position);
            window = new SettingsWindow(cfg, at.WorkingArea, Native.Scale(at.Bounds.Location), () => { cfg.Write(); hotkey.PrintScreen = cfg.PrintScreen; }, OverAdmin, ClickUpdate) { Icon = tray.Icon };
            window.FormClosed += (s, e) => { window.Dispose(); window = null; };
            if (found != null) Say("UPDATE TO " + found.Version);
            window.Show();
            Native.Front(window.Handle);
        }

        // -= Windows hides keys typed into admin programs from normal ones =-
        bool OverAdmin(bool on)
        {
            if (!(Startup.Admin ? (on ? Startup.MakeTask() : Startup.DropTask()) : Startup.Ask(on))) return false;
            cfg.OverAdmin = on;
            cfg.Write();
            if (on == Startup.Admin) return true;
            if (on) Process.Start(Application.ExecutablePath, "--again --quiet");
            else Process.Start("explorer.exe", "\"" + Application.ExecutablePath + "\"");
            ExitThread();
            return true;
        }

        // --== UPDATES ==--
        void Say(string s) { updateItem.Text = s; window?.Update(s); }

        async void ClickUpdate() { if (found != null) await Install(); else await Check(false); }

        // -= Install a new version while nothing is open, or say that there is one =-
        async Task Auto()
        {
            await Check(true);
            if (found == null) return;
            if (cfg.AutoUpdate)
            {
                if (screen != null || thumb != null || window != null || editing > 0) { look.Interval = 5 * 60 * 1000; return; }
                if (Startup.RunUpdateTask()) return;
            }
            if (told == found.Version) return;
            told = found.Version;
            tray.ShowBalloonTip(6000, "Snipping-Tool", "Version " + found.Version + " is ready to install.", ToolTipIcon.None);
        }

        async Task Check(bool quiet)
        {
            if (busy) return;
            busy = true;
            if (!quiet) Say("CHECKING");
            try
            {
                found = await Updater.Check(Updater.Now);
                Say(found != null ? "UPDATE TO " + found.Version : quiet ? "CHECK FOR UPDATE" : "UP TO DATE");
            }
            catch (Exception) { Say(quiet ? "CHECK FOR UPDATE" : "CHECK FAILED, TRY AGAIN"); }
            busy = false;
        }

        async Task Install()
        {
            if (busy) return;
            busy = true;
            Say("DOWNLOADING");
            try { if (!Startup.RunUpdateTask()) Updater.Install(await Updater.Fetch(found)); Say("INSTALLING"); }
            catch (System.ComponentModel.Win32Exception) { Say("UPDATE TO " + found.Version); }
            catch (Exception) { Say("UPDATE FAILED, TRY AGAIN"); }
            busy = false;
        }

        protected override void ExitThreadCore() { tray.Visible = false; tray.Dispose(); base.ExitThreadCore(); }
    }
}
