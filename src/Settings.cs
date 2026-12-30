using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace LeftStick
{
    public sealed class Settings
    {
        public const int DefaultHoldMs = 40;
        public const int MinHoldMs = 1;
        public const int MaxHoldMs = 1000;

        public int HoldMs { get; set; }
        /// <summary>The user was already asked to install the drivers</summary>
        public bool AskedForDrivers { get; set; }
        /// <summary>Controllers this app hid, to show them again when it closes</summary>
        public List<string> Hidden { get; set; }

        public Settings()
        {
            HoldMs = DefaultHoldMs;
            Hidden = new List<string>();
        }

        public static int Clamp(int ms)
        {
            return Math.Max(MinHoldMs, Math.Min(MaxHoldMs, ms));
        }

        public static Settings Load(string file)
        {
            Settings settings = null;
            try
            {
                settings = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(file));
            }
            catch (Exception)
            {
                // none yet, or damaged: the defaults
            }
            settings = settings ?? new Settings();
            settings.HoldMs = Clamp(settings.HoldMs);
            settings.Hidden = settings.Hidden ?? new List<string>();
            return settings;
        }

        public void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, new JavaScriptSerializer().Serialize(this));
        }
    }
}
