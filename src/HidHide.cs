using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LeftStick
{
    /// <summary>
    /// Hides the real controller from the other programs, with the HidHide driver. Its command line
    /// tool needs no admin rights, but fails while the HidHide window is open.
    /// </summary>
    public static class HidHide
    {
        private static readonly string Cli = Path.Combine(
            Environment.GetEnvironmentVariable("ProgramW6432") ?? @"C:\Program Files",
            @"Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe");

        public static bool Installed
        {
            get { return File.Exists(Cli); }
        }

        private static string Run(params string[] args)
        {
            var info = new ProcessStartInfo(Cli, string.Join(" ", args))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (var process = Process.Start(info))
            {
                process.StandardInput.Close();
                var output = process.StandardOutput.ReadToEndAsync();
                if (!process.WaitForExit(10000))
                {
                    process.Kill();
                    throw new InvalidOperationException("HidHide does not answer");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("Close the HidHide window, or restart Windows if it was just installed");
                return output.Result;
            }
        }

        private static string Quote(string text)
        {
            return "\"" + text + "\"";
        }

        /// <summary>Lets this program see hidden controllers</summary>
        public static void AllowProgram(string exe)
        {
            if (Run("--app-list").IndexOf(Quote(exe), StringComparison.OrdinalIgnoreCase) < 0)
                Run("--app-reg", Quote(exe));
        }

        /// <summary>
        /// The connected XInput controllers in the output of --dev-gaming, without the ones of ViGEmBus:
        /// those have a plain number as their USB instance.
        /// </summary>
        public static List<string> ParseControllers(string json)
        {
            var result = new List<string>();
            foreach (Dictionary<string, object> group in (IEnumerable)new JavaScriptSerializer().DeserializeObject(json))
                foreach (Dictionary<string, object> device in (IEnumerable)group["devices"])
                {
                    var path = (string)device["deviceInstancePath"];
                    var parent = (string)device["baseContainerDeviceInstancePath"];
                    if ((bool)device["present"] && (bool)device["gamingDevice"]
                        && path.IndexOf("&IG_", StringComparison.OrdinalIgnoreCase) >= 0
                        && !Regex.IsMatch(parent, @"^USB\\VID_045E&PID_028E\\\d{1,3}$", RegexOptions.IgnoreCase))
                        result.Add(path);
                }
            return result;
        }

        /// <summary>Hides the connected controllers</summary>
        /// <returns>the ones that were not hidden before</returns>
        public static List<string> HideControllers()
        {
            string hidden = Run("--dev-list");
            var added = new List<string>();
            foreach (string device in ParseControllers(Run("--dev-gaming")))
            {
                if (hidden.IndexOf(Quote(device), StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Run("--dev-hide", Quote(device));
                added.Add(device);
            }
            if (Run("--cloak-state").Contains("--cloak-off")) Run("--cloak-on");
            return added;
        }

        public static void Show(string device)
        {
            Run("--dev-unhide", Quote(device));
        }
    }
}
