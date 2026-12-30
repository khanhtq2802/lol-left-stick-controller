using System;
using System.Runtime.InteropServices;

namespace LeftStick
{
    /// <summary>State of a controller. XINPUT_GAMEPAD and XUSB_REPORT have the same layout.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Pad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short LeftX;
        public short LeftY;
        public short RightX;
        public short RightY;
    }

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct XInputState
        {
            public uint Packet;
            public Pad Pad;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct XInputVibration
        {
            public ushort Left;
            public ushort Right;
        }

        [DllImport("xinput1_4.dll")]
        internal static extern uint XInputGetState(uint slot, out XInputState state);
        [DllImport("xinput1_4.dll")]
        internal static extern uint XInputSetState(uint slot, ref XInputVibration vibration);
        [DllImport("user32.dll")]
        internal static extern short GetAsyncKeyState(int key);

        [DllImport("winmm.dll")]
        internal static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")]
        internal static extern uint timeEndPeriod(uint ms);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr routine, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")]
        internal static extern uint WaitForSingleObject(IntPtr handle, uint ms);
        [DllImport("kernel32.dll")]
        internal static extern bool CloseHandle(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate void RumbleCallback(IntPtr client, IntPtr target, byte large, byte small, byte led, IntPtr data);

        private const string ViGEm = "ViGEmClient.dll";
        internal const uint ViGEmSuccess = 0x20000000;

        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vigem_alloc();
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vigem_free(IntPtr client);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern uint vigem_connect(IntPtr client);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vigem_disconnect(IntPtr client);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vigem_target_x360_alloc();
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vigem_target_free(IntPtr target);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern uint vigem_target_add(IntPtr client, IntPtr target);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern uint vigem_target_remove(IntPtr client, IntPtr target);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern uint vigem_target_x360_update(IntPtr client, IntPtr target, Pad report);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern uint vigem_target_x360_get_user_index(IntPtr client, IntPtr target, out uint index);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern uint vigem_target_x360_register_notification(IntPtr client, IntPtr target, RumbleCallback callback, IntPtr data);
        [DllImport(ViGEm, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vigem_target_x360_unregister_notification(IntPtr target);
    }

    /// <summary>
    /// Waits about a millisecond. Thread.Sleep(1) can take 15 ms: Windows 11 ignores timeBeginPeriod
    /// for programs without a visible window.
    /// </summary>
    internal sealed class PreciseTimer : IDisposable
    {
        private readonly IntPtr timer;

        public PreciseTimer()
        {
            // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS. Zero before Windows 10 1803.
            timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 2, 0x1F0003);
            Native.timeBeginPeriod(1);
        }

        public void Wait()
        {
            long due = -10000; // 1 ms, in units of 100 ns
            if (timer != IntPtr.Zero && Native.SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                Native.WaitForSingleObject(timer, 100);
            else
                System.Threading.Thread.Sleep(1);
        }

        public void Dispose()
        {
            if (timer != IntPtr.Zero) Native.CloseHandle(timer);
            Native.timeEndPeriod(1);
        }
    }
}
