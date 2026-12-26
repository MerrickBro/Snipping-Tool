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
            if (what == "--snip" || what == "--text" || what == "--color" || what == "--repeat") return Snip(what);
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
        static int Snip(string what)
        {
            using (var cover = new Mutex(false, @"Local\MerrickBro.Snipping-Tool.Cover"))
            {
                try { if (!cover.WaitOne(0)) return 0; } catch (AbandonedMutexException) { }
                var before = Native.GetForegroundWindow();
                var area = SystemInformation.VirtualScreen;
                Native.CloseThumbs();
                Bitmap frame;
                if (what == "--repeat")
                {
                    var last = Rectangle.Intersect(Last.Read(out var text), area);
                    if (last.Width > 3 && last.Height > 3)
                    {
                        try { frame = Native.Grab(last); } catch (System.ComponentModel.Win32Exception) { return 1; } finally { cover.ReleaseMutex(); }
                        Start(s => s.Repeat(frame, last, text));
                        return 0;
                    }
                }
                try { frame = Native.Grab(area); } catch (System.ComponentModel.Win32Exception) { return 1; }
                Start(s => s.Snip(frame, area, before, what == "--text" ? Mode.Text : what == "--color" ? Mode.Color : (Mode?)null, cover));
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
        public void Snip(Bitmap frame, Rectangle area, IntPtr before, Mode? mode, Mutex cover)
        {
            Hold();
            var home = Screen.FromPoint(Cursor.Position).Bounds;
            var screen = new SnipScreen(frame, area, Native.Windows(), Screen.AllScreens.Select(x => x.Bounds), home, Native.Scale(home.Location), mode ?? cfg.Mode);
            screen.FormClosed += async (s, e) =>
            {
                Native.Tell(Say.Cover);
                cover.ReleaseMutex();
                Native.Front(before);
                if (screen.Mode < Mode.Text && cfg.Mode != screen.Mode) { cfg.Mode = screen.Mode; cfg.Write(); }
                if (screen.Picked != null) Swatch(screen.Picked.Value, screen.Where);
                if (screen.Snip != null)
                {
                    if (screen.Mode != Mode.Freeform) Last.Write(screen.Area, screen.Mode == Mode.Text);
                    if (screen.Mode == Mode.Text) await Grab(screen.Snip, screen.Where); else await Keep(screen.Snip, screen.Where, screen.Area);
                }
                Let();
            };
            screen.Show();
            Native.Tell(Say.Cover, screen.Handle);
        }

        // -= The last area again, with no snip screen =-
        public async void Repeat(Bitmap snip, Rectangle area, bool text)
        {
            Hold();
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            await Task.Yield();
            var at = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
            if (text) await Grab(snip, at); else await Keep(snip, at, area);
            Let();
        }

        // -= Clipboard, folder, thumbnail =-
        async Task Keep(Bitmap snip, Point at, Rectangle area)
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
            var t = Show(snip, null, null, note, at, () => { if (!kept) snip.Dispose(); });

            // -= Hand the snip over to one of the buttons =-
            async void Use(Func<Task> go)
            {
                if (kept) return;
                kept = true;
                Hold();
                var job = go();
                t.Close();
                await job;
                Let();
            }

            void Edit()
            {
                Hold();
                var e = new Editor(snip, file, work, scale) { Icon = Face() };
                e.FormClosed += (s, x) => { e.Dispose(); Let(); };
                e.Show();
                Native.Front(e.Handle);
            }

            void Stick()
            {
                Hold();
                var p = new Pin(snip, area, work, scale);
                p.FormClosed += (s, x) => { p.Dispose(); Let(); };
                p.Show();
            }

            t.Click += (s, e) => Use(() => { Edit(); return Task.CompletedTask; });
            t.Add("EDIT", () => Use(() => { Edit(); return Task.CompletedTask; }));
            t.Add("TEXT", () => Use(() => Grab(snip, at)));
            t.Add("PIN", () => Use(() => { Stick(); return Task.CompletedTask; }));
            if (file != null) t.Add("FOLDER", () => Folder(cfg, file));
            t.Add("X", t.Close);

            var code = await Task.Run(() => { using (var m = new MemoryStream(png)) using (var b = new Bitmap(m)) return Codes.Read(b); });
            if (code != null && !t.IsDisposed) t.Add("QR", () => Use(() => { snip.Dispose(); Words(code, true, at); return Task.CompletedTask; }), true);
        }

        Thumb Show(Bitmap snip, string words, Color? color, string note, Point at, Action closed = null)
        {
            Hold();
            var t = new Thumb(snip, words, color, note, Screen.FromPoint(at).WorkingArea, Native.Scale(at));
            t.FormClosed += (s, e) => { closed?.Invoke(); t.Dispose(); Let(); };
            t.Show();
            return t;
        }

        // -= A picked color, copied as hex =-
        void Swatch(Color c, Point at)
        {
            string hex = SnipScreen.Hex(c), rgb = c.R + ", " + c.G + ", " + c.B;
            var ok = Store.Copy(hex);
            if (ok && !cfg.Thumbnail) return;
            string Note(string s, bool copied) => copied ? "COPIED  " + s : "CLIPBOARD IS BUSY";
            var t = Show(null, null, c, Note(hex, ok), at);
            t.Click += (s, e) => t.Close();
            t.Add("HEX", () => t.Note = Note(hex, Store.Copy(hex)));
            t.Add("RGB", () => t.Note = Note(rgb, Store.Copy(rgb)));
            t.Add("X", t.Close);
        }

        // -= Copied words, with a button when they are a web link =-
        void Words(string text, bool qr, Point at, string code = null)
        {
            var link = qr && Codes.IsLink(text);
            var ok = Store.Copy(text);
            if (ok && !cfg.Thumbnail) return;
            var t = Show(null, text, null, !ok ? "CLIPBOARD IS BUSY" : link ? "LINK COPIED" : "TEXT COPIED", at);
            t.Click += (s, e) => t.Close();
            if (link) t.Add("OPEN", () => { try { Process.Start(new Uri(text).AbsoluteUri); } catch (System.ComponentModel.Win32Exception) { } t.Close(); });
            t.Add("CLOSE", t.Close);
            if (code != null) t.Add("QR", () => { Words(code, true, at); t.Close(); }, true);
        }

        // -= Text or a QR code in the snip to the clipboard =-
        async Task Grab(Bitmap snip, Point at)
        {
            string text, code = null, note = null;
            try
            {
                var main = false;
                code = await Task.Run(() => Codes.Read(snip, out main));
                if (main) { Words(code, true, at); return; }
                var wait = cfg.Thumbnail ? Show(null, "", null, "READING TEXT", at) : null;
                try { text = await Task.Run(() => Reader.Read(snip)); } finally { if (wait != null && !wait.IsDisposed) wait.Close(); }
                if (text.Length == 0 && code != null) { Words(code, true, at); return; }
                if (text.Length == 0) note = "NO TEXT FOUND";
            }
            catch (Exception e) { note = "COULD NOT READ THE TEXT"; text = e.Message; }
            finally { snip.Dispose(); }
            if (note == null) { Words(text, false, at, code); return; }
            var t = Show(null, text, null, note, at);
            t.Click += (s, e) => t.Close();
            t.Add("CLOSE", t.Close);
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
