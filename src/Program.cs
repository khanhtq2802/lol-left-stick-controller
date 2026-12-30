using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("LOL Left Stick Controller")]
[assembly: AssemblyProduct("LOL Left Stick Controller")]

namespace LeftStick
{
    internal static class Program
    {
        private const string Name = "LOL Left Stick Controller";
        private const string Id = "lol-left-stick-controller";

        private static readonly string Folder = AppDomain.CurrentDomain.BaseDirectory;
        private static readonly string SettingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Id, "settings.json");
        private static readonly object Sync = new object();

        private static Settings settings;
        private static Engine engine;
        private static HubLink hub;
        private static Control ui;
        private static NotifyIcon tray;
        private static string status = "Starting";
        private static bool programAllowed;
        private static int installing;

        [STAThread]
        private static void Main(string[] args)
        {
            // the hub closes the app by starting it a second time, see its README
            bool quit = Array.IndexOf(args, "--hub-quit") >= 0;
            bool first;
            using (var mutex = new Mutex(true, @"Local\" + Id, out first))
            using (var quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + Id + "-quit"))
            {
                if (!first || quit)
                {
                    if (quit && !first) quitEvent.Set();
                    return;
                }
                Application.EnableVisualStyles();
                ui = new Control();
                ui.CreateControl();
                IntPtr handle = ui.Handle; // made here, so the other threads can use BeginInvoke
                ThreadPool.RegisterWaitForSingleObject(quitEvent, (state, timedOut) => ui.BeginInvoke((Action)Application.Exit), null, -1, true);

                settings = Settings.Load(SettingsFile);
                hub = new HubLink(OnSet, connected => ui.BeginInvoke((Action)(() => ShowTray(!connected))));
                engine = new Engine(new RealInput(), settings.HoldMs, Prepare, HideControllers, text =>
                {
                    status = text;
                    Refresh();
                });
                Refresh();
                hub.Start();
                engine.Start();
                ui.BeginInvoke((Action)AskForDrivers);
                Application.Run();

                engine.Stop();
                ShowControllers();
                ShowTray(false);
                GC.KeepAlive(mutex);
            }
        }

        // ---- the engine

        private static string Prepare()
        {
            if (installing != 0) return "Installing the drivers";
            // before the first look at the controllers: a hidden one is only seen by an allowed program
            if (!programAllowed && HidHide.Installed)
            {
                HidHide.AllowProgram(Application.ExecutablePath);
                programAllowed = true;
            }
            return VirtualPad.DriverReady() ? null : "ViGEmBus is not installed";
        }

        private static string HideControllers()
        {
            if (!HidHide.Installed) return "Running, but games also see the real controller";
            List<string> added = HidHide.HideControllers();
            if (added.Count > 0)
                lock (Sync)
                {
                    foreach (string device in added)
                        if (!settings.Hidden.Contains(device)) settings.Hidden.Add(device);
                    settings.Save(SettingsFile);
                }
            return null;
        }

        /// <summary>Without this app the games need the real controller again</summary>
        private static void ShowControllers()
        {
            foreach (string device in settings.Hidden.ToArray())
            {
                try
                {
                    HidHide.Show(device);
                    settings.Hidden.Remove(device);
                }
                catch (Exception)
                {
                    // tried again when the app closes the next time
                }
            }
            settings.Save(SettingsFile);
        }

        // ---- the settings in the hub

        private static void OnSet(string id, object value)
        {
            if (id == "drivers")
            {
                ui.BeginInvoke((Action)InstallDrivers);
                return;
            }
            if (id != "holdMs") return;
            try
            {
                lock (Sync)
                {
                    settings.HoldMs = Settings.Clamp((int)Math.Round(Convert.ToDouble(value)));
                    engine.HoldMs = settings.HoldMs;
                    settings.Save(SettingsFile);
                }
            }
            catch (Exception error)
            {
                if (!(error is FormatException || error is InvalidCastException)) throw;
            }
            Refresh();
        }

        private static void Refresh()
        {
            var items = new List<object>();
            if (DriversMissing())
                items.Add(new
                {
                    type = "action",
                    id = "drivers",
                    label = "Install the drivers",
                    hint = "ViGEmBus makes the virtual controller, HidHide hides the real one from the game"
                });
            items.Add(new
            {
                type = "number",
                id = "holdMs",
                label = "Time in the center (ms)",
                hint = "How long the left stick is centered after a left click. Default " + Settings.DefaultHoldMs + ".",
                value = settings.HoldMs,
                min = Settings.MinHoldMs,
                max = Settings.MaxHoldMs
            });
            hub.Show(new { status = status, badge = false, since = (object)null, items = items });
        }

        /// <summary>Only for when the app runs without the hub</summary>
        private static void ShowTray(bool visible)
        {
            if (!visible)
            {
                if (tray != null) tray.Dispose();
                tray = null;
                return;
            }
            if (tray != null) return;
            var menu = new ContextMenuStrip();
            menu.Opening += (sender, e) =>
            {
                e.Cancel = false;
                menu.Items.Clear();
                menu.Items.Add(status).Enabled = false;
                if (DriversMissing()) menu.Items.Add("Install the drivers", null, (s, a) => InstallDrivers());
                menu.Items.Add("Quit", null, (s, a) => Application.Exit());
            };
            tray = new NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                Text = Name,
                ContextMenuStrip = menu,
                Visible = true
            };
        }

        // ---- the drivers

        private static bool DriversMissing()
        {
            return !HidHide.Installed || !VirtualPad.DriverReady();
        }

        private static void AskForDrivers()
        {
            if (settings.AskedForDrivers || !DriversMissing()) return;
            settings.AskedForDrivers = true;
            settings.Save(SettingsFile);
            var answer = MessageBox.Show(
                Name + " needs two free drivers by Nefarius:\n\n"
                + "- ViGEmBus makes the virtual controller\n"
                + "- HidHide hides the real controller from the game\n\n"
                + "Install them now? Windows asks for permission for each one. A restart may be needed afterwards.",
                Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer == DialogResult.Yes) InstallDrivers();
        }

        private static void InstallDrivers()
        {
            if (Interlocked.Exchange(ref installing, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(state =>
            {
                try
                {
                    if (!VirtualPad.DriverReady()) RunSetup("ViGEmBus_*.exe");
                    if (!HidHide.Installed) RunSetup("HidHide_*.exe");
                }
                catch (Exception error)
                {
                    // also when the user says no to the question of Windows
                    string message = error.Message;
                    ui.BeginInvoke((Action)(() => MessageBox.Show(
                        "The drivers were not installed: " + message, Name, MessageBoxButtons.OK, MessageBoxIcon.Warning)));
                }
                finally
                {
                    Interlocked.Exchange(ref installing, 0);
                    Refresh();
                }
            });
        }

        private static void RunSetup(string pattern)
        {
            string[] files = Directory.GetFiles(Path.Combine(Folder, "drivers"), pattern);
            if (files.Length == 0) throw new FileNotFoundException("the setup file is missing");
            using (var process = Process.Start(new ProcessStartInfo(files[0]) { UseShellExecute = true, Verb = "runas" }))
                if (process != null) process.WaitForExit();
        }
    }
}
