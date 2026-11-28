using System;
using FivePRS.Core.Civilian;

namespace FivePRS.Core.Police
{
    public enum SpeedClockSource
    {
        FrontRadar,
        RearRadar,
        Lidar
    }

    public sealed class SpeedClock
    {
        public const int MaxSpeed = 400;
        public const int MaxDistance = 2_000;
        public const int MaxModelLength = 40;
        public const int MaxLocationLength = 80;
        public const int KeepDays = 30;

        public int Id { get; set; }
        public SpeedClockSource Source { get; set; }
        public int Speed { get; set; }
        public int? Fast { get; set; }
        public string Units { get; set; } = "mph";
        public int? Distance { get; set; }
        public string? Plate { get; set; }
        public string? Model { get; set; }
        public string Location { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        public bool Normalize()
        {
            if (!Enum.IsDefined(typeof(SpeedClockSource), Source) || Speed < 0 || Speed > MaxSpeed) return false;

            Units = Units == "kmh" ? "kmh" : "mph";
            Fast = Fast is > 0 and <= MaxSpeed && Fast > Speed ? Fast : null;
            Distance = Source == SpeedClockSource.Lidar && Distance is >= 0 and <= MaxDistance ? Distance : null;
            Plate = CivilianRules.TryNormalizePlate(Plate ?? string.Empty, out var plate) ? plate : null;
            Model = Trim(Model, MaxModelLength);
            Location = Trim(Location, MaxLocationLength) ?? string.Empty;
            return true;
        }

        private static string? Trim(string? text, int max)
        {
            var value = text?.Trim();
            if (string.IsNullOrEmpty(value)) return null;
            return value!.Length > max ? value.Substring(0, max) : value;
        }
    }
}
