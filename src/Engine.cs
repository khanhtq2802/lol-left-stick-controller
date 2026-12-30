using System;
using System.Diagnostics;
using System.Threading;

namespace LeftStick
{
    /// <summary>The real controllers and the mouse. Replaced by a fake one in the tests.</summary>
    public interface IInput
    {
        bool Read(int slot, out Pad pad);
        bool IsLeftButtonDown();
        void Rumble(int slot, byte large, byte small);
    }

    public sealed class RealInput : IInput
    {
        public bool Read(int slot, out Pad pad)
        {
            Native.XInputState state;
            bool connected = Native.XInputGetState((uint)slot, out state) == 0;
            pad = state.Pad;
            return connected;
        }

        /// <summary>Only looks at the button: the click itself goes to the game untouched</summary>
        public bool IsLeftButtonDown()
        {
            return (Native.GetAsyncKeyState(1) & 0x8000) != 0;
        }

        public void Rumble(int slot, byte large, byte small)
        {
            var vibration = new Native.XInputVibration { Left = (ushort)(large * 257), Right = (ushort)(small * 257) };
            Native.XInputSetState((uint)slot, ref vibration);
        }
    }

    /// <summary>Decides when the stick is centered: for a set time from each press of the button</summary>
    public sealed class ClickHold
    {
        private bool wasDown;
        private double until = double.NegativeInfinity;

        public bool Update(bool isDown, double nowMs, int holdMs)
        {
            if (isDown && !wasDown) until = nowMs + holdMs;
            wasDown = isDown;
            return nowMs < until;
        }
    }

    /// <summary>Copies the real controller to a virtual one, with the left stick centered after a click</summary>
    public sealed class Engine
    {
        private const int Retry = 1000;
        // a controller that is gone for a shorter time keeps its virtual one, centered
        private const int GoneAfter = 500;

        private readonly IInput input;
        private readonly Func<string> prepare;
        private readonly Func<string> onController;
        private readonly Action<string> onStatus;
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly Thread thread;
        private string status;

        /// <summary>How long the stick stays centered</summary>
        public volatile int HoldMs;

        /// <param name="prepare">Runs before the controllers are looked at. Returns why it can't go on yet, or null.</param>
        /// <param name="onController">Runs when a controller is found, before the virtual one is made. Returns a warning, or null.</param>
        public Engine(IInput input, int holdMs, Func<string> prepare, Func<string> onController, Action<string> onStatus)
        {
            this.input = input;
            this.prepare = prepare;
            this.onController = onController;
            this.onStatus = onStatus;
            HoldMs = holdMs;
            thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest };
        }

        public void Start()
        {
            thread.Start();
        }

        public void Stop()
        {
            stop.Set();
            thread.Join(15000);
        }

        private void SetStatus(string text)
        {
            if (status == text) return;
            status = text;
            onStatus(text);
        }

        private void Run()
        {
            while (!stop.WaitOne(0))
            {
                string problem;
                try
                {
                    problem = prepare() ?? Connect();
                }
                catch (Exception error)
                {
                    problem = error.Message;
                }
                if (problem == null) continue;
                SetStatus(problem);
                stop.WaitOne(Retry);
            }
        }

        /// <summary>Runs for as long as a controller is connected. Returns why there is nothing to do, or null.</summary>
        private string Connect()
        {
            Pad pad;
            int slot = 0;
            while (slot < 4 && !input.Read(slot, out pad)) slot++;
            if (slot == 4) return "Waiting for a controller";

            string warning = onController();
            int virtualSlot;
            using (var output = new VirtualPad((large, small) => input.Rumble(slot, large, small)))
            {
                virtualSlot = output.Slot;
                SetStatus(warning ?? "Running");
                Forward(slot, output);
            }
            input.Rumble(slot, 0, 0);

            // Windows removes the virtual controller a little later, it must not be taken for a real one
            for (int i = 0; i < 40 && virtualSlot >= 0 && input.Read(virtualSlot, out pad); i++) Thread.Sleep(50);
            return null;
        }

        private void Forward(int slot, VirtualPad output)
        {
            var click = new ClickHold();
            var clock = Stopwatch.StartNew();
            double lastSeen = 0;
            using (var timer = new PreciseTimer())
            {
                while (!stop.WaitOne(0))
                {
                    double now = clock.Elapsed.TotalMilliseconds;
                    bool centered = click.Update(input.IsLeftButtonDown(), now, HoldMs);
                    Pad pad;
                    if (input.Read(slot, out pad)) lastSeen = now;
                    else if (now - lastSeen > GoneAfter) return;
                    else pad = new Pad();
                    if (centered) pad.LeftX = pad.LeftY = 0;
                    output.Send(pad);
                    timer.Wait();
                }
            }
        }
    }
}
