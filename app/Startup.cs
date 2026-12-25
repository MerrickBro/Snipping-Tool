// --== START WITH WINDOWS ==--
using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace SnippingTool
{
    static class Startup
    {
        // --== VARIABLES ==--
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Snipping-Tool", Task = "MerrickBro Snipping-Tool", UpdateTask = Task + " Update";
        static readonly string Exe = typeof(Startup).Assembly.Location;
        public static readonly string Listener = Path.Combine(Path.GetDirectoryName(Exe), "Snipping-Tool.exe");
        public static readonly bool Admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        public static bool On
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Run)) return k?.GetValue(Name) != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Run))
                    if (value) k.SetValue(Name, "\"" + Listener + "\" --quiet"); else k.DeleteValue(Name, false);
            }
        }

        static int Schtasks(string args)
        {
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args) { UseShellExecute = false, CreateNoWindow = true }))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        // -= A task is the only way to start as admin without a question each time =-
        public static bool MakeTask() { return Make(Task, Listener, "--quiet"); }
        public static bool MakeUpdateTask() { return Make(UpdateTask, Exe, "--update"); }

        static bool Make(string name, string exe, string args)
        {
            var me = SecurityElement.Escape(WindowsIdentity.GetCurrent().User.Value);
            var xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<Principals><Principal id=\"A\"><UserId>" + me + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority></Settings>" +
                "<Actions Context=\"A\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>" + args + "</Arguments></Exec></Actions></Task>";
            var file = Path.Combine(Path.GetDirectoryName(Exe), "task.xml");
            File.WriteAllText(file, xml, Encoding.Unicode);
            try { return Schtasks("/Create /F /TN \"" + name + "\" /XML \"" + file + "\"") == 0; }
            finally { File.Delete(file); }
        }

        public static bool DropTask() { return Schtasks("/Delete /F /TN \"" + Task + "\"") == 0; }
        public static bool DropUpdateTask() { return Schtasks("/Delete /F /TN \"" + UpdateTask + "\"") == 0; }
        public static bool RunUpdateTask() { return Schtasks("/Run /TN \"" + UpdateTask + "\"") == 0; }

        // -= Ask for admin once to add or remove the task =-
        public static bool Ask(bool on)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Exe, on ? "--task on" : "--task off") { UseShellExecute = true, Verb = "runas" }))
                {
                    p.WaitForExit();
                    return p.ExitCode == 0;
                }
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }
}
