// Runs the engine with a fake controller and mouse, and reads the real virtual controller back
// through XInput. Needs ViGEmBus.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace LeftStick
{
    internal static class EngineTest
    {
        private const int Clicks = 20;
        private const int FirstClick = 2500;
        private const int Interval = 250;
        private const int Pressed = 120;
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static int failures;

        private sealed class FakeInput : IInput
        {
            public volatile bool Connected = true;

            // only slot 0 is fake, the engine has to see its virtual controller go away
            public bool Read(int slot, out Pad pad)
            {
                pad = new Pad { Buttons = 0x1000, RightTrigger = 200, LeftX = 30000, LeftY = -20000, RightX = 12345 };
                return slot == 0 && Connected;
            }

            public bool IsLeftButtonDown()
            {
                double t = Clock.Elapsed.TotalMilliseconds - FirstClick;
                return t >= 0 && t < Clicks * Interval && t % Interval < Pressed;
            }

            public void Rumble(int slot, byte large, byte small) { }
        }

        private static void Check(string name, bool ok, string detail)
        {
            Console.WriteLine((ok ? "ok    " : "FAIL  ") + name + (detail == null ? "" : ": " + detail));
            if (!ok) failures++;
        }

        private static bool[] Slots()
        {
            var real = new RealInput();
            Pad pad;
            return Enumerable.Range(0, 4).Select(i => real.Read(i, out pad)).ToArray();
        }

        private static bool WaitFor(Func<bool> condition, int ms)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                if (clock.ElapsedMilliseconds > ms) return false;
                Thread.Sleep(20);
            }
            return true;
        }

        private static int Main()
        {
            var click = new ClickHold();
            Check("centered on press", click.Update(true, 0, 40) && click.Update(true, 39, 40), null);
            Check("back while still pressed", !click.Update(true, 40, 40), null);
            Check("not on release", !click.Update(false, 50, 40), null);
            Check("a new press starts again", click.Update(true, 60, 40) && !click.Update(false, 100, 40), null);
            Check("default is 40 ms", Settings.Load("does-not-exist").HoldMs == 40, null);

            const string json = "[{\"friendlyName\":\"x\",\"devices\":["
                + "{\"present\":true,\"gamingDevice\":true,\"deviceInstancePath\":\"HID\\\\VID_045E&PID_028E&IG_00\\\\3&3\",\"baseContainerDeviceInstancePath\":\"USB\\\\VID_045E&PID_028E\\\\01\"},"
                + "{\"present\":false,\"gamingDevice\":true,\"deviceInstancePath\":\"HID\\\\A&IG_00\\\\1\",\"baseContainerDeviceInstancePath\":\"USB\\\\A\\\\6&1\"},"
                + "{\"present\":true,\"gamingDevice\":true,\"deviceInstancePath\":\"HID\\\\WHEEL\\\\1\",\"baseContainerDeviceInstancePath\":\"USB\\\\WHEEL\\\\6&1\"},"
                + "{\"present\":true,\"gamingDevice\":true,\"deviceInstancePath\":\"HID\\\\VID_045E&PID_02FF&IG_00\\\\8&8\",\"baseContainerDeviceInstancePath\":\"USB\\\\VID_2DC8&PID_2027\\\\0000\"}]}]";
            var found = HidHide.ParseControllers(json);
            Check("hides only the real controller", found.Count == 1 && found[0].EndsWith(@"8&8"), string.Join(", ", found));

            bool[] before = Slots();
            var input = new FakeInput();
            var statuses = new List<string>();
            var engine = new Engine(input, 40, () => null, () => null, text => { lock (statuses) statuses.Add(text); });
            engine.Start();
            int slot = -1;
            WaitFor(() => (slot = Array.FindIndex(Slots().Select((s, i) => s && !before[i]).ToArray(), s => s)) >= 0, 2000);
            Check("virtual controller appears", slot >= 0, "slot " + slot);
            if (slot < 0) return 1;

            var real = new RealInput();
            var times = new List<double>();
            var starts = new List<double>();
            double start = -1;
            bool othersOk = true, sticksOk = true;
            using (var timer = new PreciseTimer())
            {
                while (Clock.Elapsed.TotalMilliseconds < FirstClick - 200) timer.Wait();
                while (Clock.Elapsed.TotalMilliseconds < FirstClick + Clicks * Interval)
                {
                    double now = Clock.Elapsed.TotalMilliseconds;
                    Pad pad;
                    real.Read(slot, out pad);
                    bool centered = pad.LeftX == 0 && pad.LeftY == 0;
                    sticksOk &= centered || (pad.LeftX == 30000 && pad.LeftY == -20000);
                    othersOk &= pad.Buttons == 0x1000 && pad.RightTrigger == 200 && pad.RightX == 12345;
                    if (centered && start < 0) { start = now; starts.Add(now); }
                    if (!centered && start >= 0) { times.Add(now - start); start = -1; }
                    timer.Wait();
                }
            }
            times.Sort();
            Check("centered once per click", times.Count == Clicks, times.Count + " of " + Clicks);
            if (times.Count == Clicks)
            {
                double median = times[Clicks / 2];
                var delays = starts.Select((s, i) => s - FirstClick - i * Interval).OrderBy(d => d).ToArray();
                Check("time in the center", Math.Abs(median - 40) < 3,
                    string.Format("{0:F1} / {1:F1} / {2:F1} ms (min, median, max)", times[0], median, times[Clicks - 1]));
                Check("delay after the click", delays[Clicks / 2] < 5,
                    string.Format("{0:F1} / {1:F1} ms (median, max)", delays[Clicks / 2], delays[Clicks - 1]));
            }
            Check("stick is either real or centered", sticksOk, null);
            Check("other inputs untouched", othersOk, null);

            input.Connected = false;
            Check("virtual controller leaves with the real one", WaitFor(() => !Slots()[slot], 4000), null);
            Check("waits for a controller", WaitFor(() => { lock (statuses) return statuses.Last() == "Waiting for a controller"; }, 4000), null);
            input.Connected = true;
            Check("comes back with it", WaitFor(() => Slots()[slot], 4000), null);
            engine.Stop();
            Check("gone after stop", WaitFor(() => !Slots()[slot], 4000), null);
            Console.WriteLine(failures == 0 ? "all passed" : failures + " failed");
            return failures == 0 ? 0 : 1;
        }
    }
}
