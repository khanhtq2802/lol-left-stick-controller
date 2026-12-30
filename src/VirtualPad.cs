using System;

namespace LeftStick
{
    /// <summary>An Xbox 360 controller made by the ViGEmBus driver</summary>
    internal sealed class VirtualPad : IDisposable
    {
        private IntPtr client;
        private IntPtr target;
        private bool added;
        // kept here, the driver library calls it from its own thread
        private readonly Native.RumbleCallback callback;

        /// <summary>The XInput slot, -1 when unknown</summary>
        public int Slot { get; private set; }

        /// <param name="rumble">large and small motor, 0 to 255</param>
        public VirtualPad(Action<byte, byte> rumble)
        {
            Slot = -1;
            callback = (c, t, large, small, led, data) => rumble(large, small);
            try
            {
                client = Native.vigem_alloc();
                Check(Native.vigem_connect(client));
                target = Native.vigem_target_x360_alloc();
                Check(Native.vigem_target_add(client, target));
                added = true;
                uint slot;
                if (Native.vigem_target_x360_get_user_index(client, target, out slot) == Native.ViGEmSuccess)
                    Slot = (int)slot;
                Native.vigem_target_x360_register_notification(client, target, callback, IntPtr.Zero);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>Whether the ViGEmBus driver is installed and running</summary>
        public static bool DriverReady()
        {
            IntPtr client = Native.vigem_alloc();
            bool ready = Native.vigem_connect(client) == Native.ViGEmSuccess;
            if (ready) Native.vigem_disconnect(client);
            Native.vigem_free(client);
            return ready;
        }

        private static void Check(uint result)
        {
            if (result != Native.ViGEmSuccess)
                throw new InvalidOperationException("ViGEmBus error 0x" + result.ToString("X8"));
        }

        public void Send(Pad pad)
        {
            Native.vigem_target_x360_update(client, target, pad);
        }

        public void Dispose()
        {
            if (target != IntPtr.Zero)
            {
                if (added)
                {
                    Native.vigem_target_x360_unregister_notification(target);
                    Native.vigem_target_x360_update(client, target, new Pad());
                    Native.vigem_target_remove(client, target);
                }
                Native.vigem_target_free(target);
                target = IntPtr.Zero;
            }
            if (client != IntPtr.Zero)
            {
                Native.vigem_disconnect(client);
                Native.vigem_free(client);
                client = IntPtr.Zero;
            }
        }
    }
}
