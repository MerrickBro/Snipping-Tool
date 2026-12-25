// --== SNIPPING-TOOL WINDOWS ==--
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
        // -= Started by the listener for one job, gone when its windows close =-
        [STAThread]
        static int Main(string[] args)
        {
            var what = args.FirstOrDefault() ?? "--snip";
            if (what == "--snip" || what == "--text") return Snip(what == "--text");
            if (what == "--task") return (args[1] == "on" ? Startup.MakeTask() : args[1] == "update" ? Startup.MakeUpdateTask() : Startup.DropTask()) ? 0 : 1;
            if (what == "--startup-on" || what == "--startup-off") { Startup.On = what == "--startup-on"; return 0; }
            if (what == "--auto") return Auto();
            if (what == "--update") return UpdateNow();
            if (what == "--update-test") return UpdateTest(args[1]);
            if (what == "--remove") return Remove();
            if (what == "--folder") { Session.Folder(Settings.Read(), null); return 0; }
            using (var one = new Mutex(true, @"Local\MerrickBro.Snipping-Tool.Settings", out var first))
            {
                if (!first) { Native.Front(Native.Window(SettingsWindow.Title)); return 0; }
                Start(s => s.OpenSettings(what == "--check" || what == "--install"));
            }
            return 0;
        }

        static void Start(Action<Session> go)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var s = new Session()) { go(s); Application.Run(s); }
        }

        // -= The screen is copied before anything else loads =-
        static int Snip(bool text)
        {
            using (var cover = new Mutex(false, @"Local\MerrickBro.Snipping-Tool.Cover"))
            {
                try { if (!cover.WaitOne(0)) return 0; } catch (AbandonedMutexException) { }
                var before = Native.GetForegroundWindow();
                var area = SystemInformation.VirtualScreen;
                Native.CloseThumbs();
                Bitmap frame;
                try { frame = Native.Grab(area); } catch (System.ComponentModel.Win32Exception) { return 1; }
                Start(s => s.Snip(frame, area, before, text, cover));
            }
            return 0;
        }

        // -= Regular check: install when nothing is open, otherwise tell the listener =-
        static int Auto()
        {
            try
            {
                var found = Task.Run(() => Updater.Check(Updater.Now)).Result;
                if (found == null) { Native.Tell(Say.None); return 0; }
                if (Settings.Read().AutoUpdate)
                {
                    if (Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).Length > 1) { Native.Tell(Say.Busy); return 0; }
                    if (Startup.RunUpdateTask()) return 0;
                }
                Session.Ready(found);
                return 0;
            }
            catch (AggregateException) { return 1; }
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

    // --== ONE JOB ==--
    class Session : ApplicationContext
    {
        // --== VARIABLES ==--
        readonly Settings cfg = Settings.Read();
        SettingsWindow window;
        Release found;
        bool busy;
        int open;

        // -= Leave once the last window is closed =-
        void Hold() { open++; }
        void Let() { if (--open == 0) ExitThread(); }

        static Icon Face() { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }

        // --== SNIP ==--
        public void Snip(Bitmap frame, Rectangle area, IntPtr before, bool text, Mutex cover)
        {
            Hold();
            var home = Screen.FromPoint(Cursor.Position).Bounds;
            var screen = new SnipScreen(frame, area, Native.Windows(), Screen.AllScreens.Select(x => x.Bounds), home, Native.Scale(home.Location), text ? Mode.Text : cfg.Mode);
            screen.FormClosed += async (s, e) =>
            {
                Native.Tell(Say.Cover);
                cover.ReleaseMutex();
                Native.Front(before);
                if (screen.Mode != Mode.Text && cfg.Mode != screen.Mode) { cfg.Mode = screen.Mode; cfg.Write(); }
                if (screen.Snip != null)
                    if (screen.Mode == Mode.Text) await Grab(screen.Snip, screen.Where); else await Keep(screen.Snip, screen.Where);
                Let();
            };
            screen.Show();
            Native.Tell(Say.Cover, screen.Handle);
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
            var kept = false;
            var t = Show(snip, null, note, work, scale, file == null ? (Action)null : () => Folder(cfg, file), () => { if (!kept) snip.Dispose(); });
            t.Edit += () =>
            {
                if (kept) return;
                kept = true;
                Hold();
                var e = new Editor(snip, file, work, scale) { Icon = Face() };
                e.FormClosed += (s, x) => { e.Dispose(); Let(); };
                e.Show();
                Native.Front(e.Handle);
                t.Close();
            };
            t.Grab += async () =>
            {
                if (kept) return;
                kept = true;
                Hold();
                t.Close();
                await Grab(snip, at);
                Let();
            };
        }

        Thumb Show(Bitmap snip, string words, string note, Rectangle work, float scale, Action folder, Action closed)
        {
            Hold();
            var t = new Thumb(snip, words, note, work, scale, folder);
            t.FormClosed += (s, e) => { closed?.Invoke(); t.Dispose(); Let(); };
            t.Show();
            return t;
        }

        // -= Text in the snip to the clipboard =-
        async Task Grab(Bitmap snip, Point at)
        {
            string text = null, note;
            try
            {
                text = await Reader.Read(snip);
                note = text == null ? "NO TEXT READER INSTALLED" : text.Length == 0 ? "NO TEXT FOUND" : Store.Copy(text) ? "TEXT COPIED" : "CLIPBOARD IS BUSY";
                if (text == null) text = "Add one in Windows Settings > Time & language > Language & region.";
            }
            catch (Exception e) { note = "COULD NOT READ THE TEXT"; text = e.Message; }
            snip.Dispose();
            if (cfg.Thumbnail || note != "TEXT COPIED") Show(null, text, note, Screen.FromPoint(at).WorkingArea, Native.Scale(at), null, null);
        }

        public static void Folder(Settings cfg, string file)
        {
            if (file != null && File.Exists(file)) { Process.Start("explorer.exe", "/select,\"" + file + "\""); return; }
            try { Directory.CreateDirectory(cfg.Target); Process.Start("explorer.exe", "\"" + cfg.Target + "\""); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        // --== SETTINGS ==--
        public async void OpenSettings(bool check)
        {
            Hold();
            var at = Screen.FromPoint(Cursor.Position);
            window = new SettingsWindow(cfg, at.WorkingArea, Native.Scale(at.Bounds.Location), () => { cfg.Write(); Native.Tell(Say.Reload); }, OverAdmin, ClickUpdate) { Icon = Face() };
            window.FormClosed += (s, e) => Let();
            window.Show();
            Native.Front(window.Handle);
            if (check) await Check();
        }

        // -= Windows hides keys typed into admin programs from normal ones =-
        bool OverAdmin(bool on)
        {
            if (!(Startup.Admin ? (on ? Startup.MakeTask() : Startup.DropTask()) : Startup.Ask(on))) return false;
            cfg.OverAdmin = on;
            cfg.Write();
            Native.CloseListener();
            if (on) Process.Start(Startup.Listener, "--again --quiet");
            else Process.Start("explorer.exe", "\"" + Startup.Listener + "\"");
            return true;
        }

        // --== UPDATES ==--
        public static void Ready(Release r) { Native.Tell(Say.Ready, (IntPtr)((long)r.Version.Major << 24 | (long)r.Version.Minor << 16 | (long)r.Version.Build)); }

        async void ClickUpdate() { if (found != null) await Install(); else await Check(); }

        async Task Check()
        {
            if (busy) return;
            busy = true;
            window.Update("CHECKING");
            try
            {
                found = await Updater.Check(Updater.Now);
                window.Update(found != null ? "UPDATE TO " + found.Version : "UP TO DATE");
            }
            catch (Exception) { window.Update("CHECK FAILED, TRY AGAIN"); }
            busy = false;
        }

        async Task Install()
        {
            if (busy) return;
            busy = true;
            window.Update("DOWNLOADING");
            try { if (!Startup.RunUpdateTask()) Updater.Install(await Updater.Fetch(found)); window.Update("INSTALLING"); }
            catch (System.ComponentModel.Win32Exception) { window.Update("UPDATE TO " + found.Version); }
            catch (Exception) { window.Update("UPDATE FAILED, TRY AGAIN"); }
            busy = false;
        }
    }
}
