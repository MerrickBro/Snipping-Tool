// --== UPDATES FROM GITHUB RELEASES ==--
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SnippingTool
{
    class Release { public Version Version; public string Url, Sha; }

    static class Updater
    {
        // --== VARIABLES ==--
        const string Latest = "https://api.github.com/repos/MerrickBro/Snipping-Tool/releases/latest";
        static readonly HttpClient Web = Client();
        public static readonly Version Now = new Version(FileVersionInfo.GetVersionInfo(typeof(Updater).Assembly.Location).FileVersion);

        static HttpClient Client()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Snipping-Tool");
            c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return c;
        }

        // -= Newest release if it is newer than this one =-
        public static async Task<Release> Check(Version than)
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(await Web.GetStringAsync(Latest));
            var v = new Version(((string)d["tag_name"]).TrimStart('v'));
            if (v <= than) return null;
            var a = ((System.Collections.IEnumerable)d["assets"]).Cast<Dictionary<string, object>>().First(x => ((string)x["name"]).EndsWith(".exe"));
            var sha = a.TryGetValue("digest", out var g) ? g as string : null;
            if (sha == null || !sha.StartsWith("sha256:")) throw new InvalidDataException("The release has no checksum");
            return new Release { Version = v, Url = (string)a["browser_download_url"], Sha = sha.Substring(7) };
        }

        // -= Download and compare with the checksum GitHub lists =-
        public static async Task<string> Fetch(Release r)
        {
            var bytes = await Web.GetByteArrayAsync(r.Url);
            using (var h = SHA256.Create())
                if (!BitConverter.ToString(h.ComputeHash(bytes)).Replace("-", "").Equals(r.Sha, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download does not match its checksum");
            var dir = Startup.Admin ? Path.Combine(Path.GetDirectoryName(typeof(Updater).Assembly.Location), "update") : Path.Combine(Path.GetTempPath(), "Snipping-Tool-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, "Snipping-Tool Installer.exe");
            File.WriteAllBytes(exe, bytes);
            return exe;
        }

        // -= The installer closes this copy and starts the new one =-
        public static void Install(string exe, bool hidden = false)
        {
            Process.Start(new ProcessStartInfo(exe, (hidden ? "/VERYSILENT" : "/SILENT") + " /SUPPRESSMSGBOXES /NORESTART /UPDATED=1") { UseShellExecute = true });
        }
    }
}
