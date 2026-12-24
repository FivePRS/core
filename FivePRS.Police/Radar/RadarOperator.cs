using System;
using System.Collections.Generic;
using System.Linq;
using CitizenFX.FiveM.Client;
using Newtonsoft.Json;

namespace FivePRS.Police.Radar
{
    public sealed class RadarAntennaSetup
    {
        public bool Xmit { get; set; } = true;
        public string Mode { get; set; } = RadarOperator.Same;
    }

    public sealed class RadarOperator
    {
        public const string Same = "same";
        public const string Opposite = "opp";

        private const string Key = "fiveprs:radar";
        private const int WatchLimit = 25;

        public RadarAntennaSetup Front { get; set; } = new() { Mode = Opposite };
        public RadarAntennaSetup Rear { get; set; } = new();
        public int FastLimit { get; set; } = -1;
        public bool FastLock { get; set; }
        public int Doppler { get; set; } = 40;
        public int Beep { get; set; } = 70;
        public int Scale { get; set; } = 100;
        public float? X { get; set; }
        public float? Y { get; set; }
        public List<string> Watch { get; set; } = new();

        public static RadarOperator Load(int defaultFastLimit)
        {
            RadarOperator? loaded = null;
            try
            {
                var json = Native.GetResourceKvpString(Key);
                if (!string.IsNullOrEmpty(json)) loaded = JsonConvert.DeserializeObject<RadarOperator>(json);
            }
            catch (JsonException)
            {
            }

            var result = loaded ?? new RadarOperator();
            if (result.FastLimit < 0) result.FastLimit = defaultFastLimit;
            return result.Clamped();
        }

        public static string NormalizePlate(string? plate) =>
            new string((plate ?? string.Empty).Where(char.IsLetterOrDigit).Take(8).ToArray()).ToUpperInvariant();

        public bool Watching(string plate) => Watch.Contains(NormalizePlate(plate));

        public void Save() => Native.SetResourceKvp(Key, JsonConvert.SerializeObject(Clamped()));

        public RadarOperator Clamped()
        {
            Front ??= new RadarAntennaSetup();
            Rear ??= new RadarAntennaSetup { Mode = Same };
            Front.Mode = Front.Mode == Same ? Same : Opposite;
            Rear.Mode = Rear.Mode == Opposite ? Opposite : Same;
            FastLimit = Math.Max(0, Math.Min(250, FastLimit));
            Doppler = Math.Max(0, Math.Min(100, Doppler));
            Beep = Math.Max(0, Math.Min(100, Beep));
            Scale = Math.Max(60, Math.Min(160, Scale));
            if (X.HasValue) X = Math.Max(0f, Math.Min(0.95f, X.Value));
            if (Y.HasValue) Y = Math.Max(0f, Math.Min(0.95f, Y.Value));
            Watch = (Watch ?? new List<string>()).Select(NormalizePlate).Where(plate => plate.Length > 0).Distinct().Take(WatchLimit).ToList();
            return this;
        }
    }
}
