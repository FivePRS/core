using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Client.Script;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client;
using FivePRS.Client.Agency;
using FivePRS.Client.Gta;
using FivePRS.Core.Config;
using FivePRS.Core.Events;
using FivePRS.Core.Models;
using FivePRS.Core.Police;
using FivePRS.Core.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace FivePRS.Police.Radar
{
    public class RadarManager : IScript
    {
        private const int UpdateMs = 200;
        private const int PlateScanMs = 1_000;
        private const int PlateMemoryMs = 120_000;
        private const int EmergencyClass = 18;
        private const float AntennaCone = 0.97f;
        private const float PlateCone = 0.95f;
        private const float MovingSpeed = 1f;
        private const float TurnErrorDegrees = 7f;
        private const string Subject = "~b~ALPR";
        private const string WatchFlag = "watch";
        private const string SharedKey = "fiveprsRadar";
        private const int DriverSeat = -1;
        private const string OperatorCallback = "radarOperator";
        private const string RemoteClosedCallback = "radarRemoteClosed";

        private static readonly JsonSerializerSettings JsonSettings = new() { ContractResolver = new CamelCasePropertyNamesContractResolver() };

        private static readonly Dictionary<string, string> FlagNames = new()
        {
            [PlateFlag.Stolen]       = "Stolen vehicle",
            [PlateFlag.Warrant]      = "Owner has a warrant",
            [PlateFlag.Unregistered] = "Unregistered",
            [PlateFlag.Suspended]    = "Owner's license suspended",
            [WatchFlag]              = "On your watch list",
        };

        private sealed class Reading
        {
            public int? Target { get; set; }
            public int? Fast { get; set; }
            public string? Direction { get; set; }
            public bool Error { get; set; }
            public int Vehicle { get; set; }
        }

        private sealed class Antenna
        {
            public Antenna(string name, float sign)
            {
                Name = name;
                Sign = sign;
            }

            public string Name { get; }
            public float Sign { get; }
            public Reading Reading { get; set; } = new();
            public bool Locked { get; set; }
        }

        private sealed class PlateRead
        {
            public string Plate { get; set; } = string.Empty;
            public string? Model { get; set; }
            public List<string> Flags { get; set; } = new();
            public bool Checked { get; set; }
            public bool Watched { get; set; }
            public int Style { get; set; }
        }

        private readonly Dictionary<string, int> _recentPlates = new();
        private readonly Dictionary<string, string> _plateDirection = new();
        private readonly Dictionary<string, PlateRead> _reads = new();
        private readonly Antenna _front = new("front", 1f);
        private readonly Antenna _rear = new("rear", -1f);

        private RadarOperator? _operator;
        private bool _on;
        private bool _shown;
        private bool _remoteOpen;
        private bool _platesLocked;
        private bool _viewing;
        private Vehicle? _sharedVehicle;
        private string _sharedPayload = string.Empty;
        private float? _lastHeading;
        private int _nextPlateScan;
        private string _lastPayload = string.Empty;

        public RadarManager()
        {
            CommandRegistry.Register(KeyCommands.Radar, new Action<int, List<object>, string>((_, __, ___) => Toggle()), false);
            KeyMappings.Register(KeyCommands.Radar, "FivePRS: Toggle radar", "F7");
            CommandRegistry.Register(KeyCommands.RadarLock, new Action<int, List<object>, string>((_, __, ___) => ToggleLock(_front)), false);
            KeyMappings.Register(KeyCommands.RadarLock, "FivePRS: Lock front radar antenna", "J");
            CommandRegistry.Register(KeyCommands.RadarRearLock, new Action<int, List<object>, string>((_, __, ___) => ToggleLock(_rear)), false);
            KeyMappings.Register(KeyCommands.RadarRearLock, "FivePRS: Lock rear radar antenna", "U");
            CommandRegistry.Register(KeyCommands.RadarRemote, new Action<int, List<object>, string>((_, __, ___) => OpenRemote()), false);
            KeyMappings.Register(KeyCommands.RadarRemote, "FivePRS: Radar operator menu", "F9");
            CommandRegistry.Register(KeyCommands.PlateLock, new Action<int, List<object>, string>((_, __, ___) => TogglePlateLock()), false);
            KeyMappings.Register(KeyCommands.PlateLock, "FivePRS: Lock plate reader", "O");

            Native.RegisterNuiCallbackType(OperatorCallback);
            API.OnNuiEvent(OperatorCallback, new Action<IDictionary<string, object>, NuiCallback>(OnOperatorChanged));
            Native.RegisterNuiCallbackType(RemoteClosedCallback);
            API.OnNuiEvent(RemoteClosedCallback, new Action<IDictionary<string, object>, NuiCallback>((_, callback) =>
            {
                CloseRemote();
                callback("ok");
            }));

            API.OnNetEvent(EventNames.ClientPlateRead, new Action<string>(OnPlateRead));
            API.OnNetEvent(EventNames.ClientRadarControl, new Action<string>(OnRemoteControl));
            API.OnEvent("onClientResourceStop", new Action<string>(name =>
            {
                if (name != Native.GetCurrentResourceName()) return;
                CloseRemote();
                Hide();
            }));

            Ticks.Add(OnTick);
        }

        private static RadarSettings Settings => ConfigManager.Settings.Radar;

        private RadarOperator Operator => _operator ??= RadarOperator.Load(Settings.SpeedAlert);

        private static bool OnDutyAsPolice => BaseAgency.Active?.Department == Department.Police;

        private void Toggle()
        {
            if (!Settings.Enabled) return;
            if (_viewing || (PatrolCar() is { } car && !IsDriver(car)))
            {
                ClientBrain.ShowNotification("The driver turns the radar on and off.", "~b~Radar");
                return;
            }
            if (!OnDutyAsPolice || PatrolCar() is null)
            {
                ClientBrain.ShowNotification("The radar works from a patrol car while you're on duty with Police.", "~b~Radar");
                return;
            }

            _on = !_on;
            _front.Locked = false;
            _rear.Locked = false;
            _platesLocked = false;
            if (!_on)
            {
                CloseRemote();
                Hide();
            }
        }

        private void ToggleLock(Antenna antenna)
        {
            if (_viewing)
            {
                ClientEvents.TriggerServer(EventNames.ServerRadarControl, antenna.Name);
                return;
            }
            if (!_on || !_shown) return;
            antenna.Locked = !antenna.Locked;
            Sound(antenna.Locked ? "lock" : "unlock");
            if (antenna.Locked) Clock(antenna);
            Send(true);
        }

        private void TogglePlateLock()
        {
            if (_viewing)
            {
                ClientEvents.TriggerServer(EventNames.ServerRadarControl, "plates");
                return;
            }
            if (!_on || !_shown || !Settings.PlateReader) return;
            _platesLocked = !_platesLocked;
            Sound(_platesLocked ? "lock" : "unlock");
            Send(true);
        }

        private void OnRemoteControl(string control)
        {
            if (!_on || !_shown) return;
            if (control == "front") ToggleLock(_front);
            else if (control == "rear") ToggleLock(_rear);
            else if (control == "plates") TogglePlateLock();
        }

        private void OpenRemote()
        {
            if (!Settings.Enabled) return;
            if (!_on && !_viewing)
            {
                ClientBrain.ShowNotification("Turn the radar on first.", "~b~Radar");
                return;
            }

            _remoteOpen = true;
            Native.SetNuiFocus(true, true);
            Native.SendNuiMessage(JsonConvert.SerializeObject(new { screen = "radar", type = "remote", payload = Operator }, JsonSettings));
        }

        private void CloseRemote()
        {
            if (!_remoteOpen) return;
            _remoteOpen = false;
            Native.SetNuiFocus(false, false);
            Native.SendNuiMessage("{\"screen\":\"radar\",\"type\":\"closeRemote\"}");
        }

        private void OnOperatorChanged(IDictionary<string, object> data, NuiCallback callback)
        {
            var updated = JObject.FromObject(data).ToObject<RadarOperator>();
            if (updated is not null)
            {
                _operator = updated.Clamped();
                _operator.Save();
                Send(true);
            }
            callback("ok");
        }

        private static bool IsDriver(Vehicle vehicle) => Native.GetPedInVehicleSeat(vehicle.Handle, DriverSeat, false) == Game.PlayerPed.Handle;

        private static bool HasPlayerPassenger(Vehicle vehicle)
        {
            var seats = Native.GetVehicleMaxNumberOfPassengers(vehicle.Handle);
            for (var seat = 0; seat < seats; seat++)
            {
                var ped = Native.GetPedInVehicleSeat(vehicle.Handle, seat, false);
                if (ped != 0 && ped != Game.PlayerPed.Handle && Native.IsPedAPlayer(ped)) return true;
            }
            return false;
        }

        private static Vehicle? PatrolCar()
        {
            var vehicle = Game.PlayerPed.CurrentVehicle;
            return vehicle is not null && vehicle.Exists() && Native.GetVehicleClass(vehicle.Handle) == EmergencyClass ? vehicle : null;
        }

        private async Task OnTick()
        {
            await API.Delay(UpdateMs);

            var vehicle = PatrolCar();
            if (vehicle is not null && Settings.Enabled && OnDutyAsPolice && !IsDriver(vehicle))
            {
                if (_on)
                {
                    _on = false;
                    Hide();
                }
                ShowShared(vehicle);
                return;
            }

            if (_viewing)
            {
                _viewing = false;
                CloseRemote();
                Hide();
            }

            if (!_on || !Settings.Enabled || !OnDutyAsPolice || vehicle is null)
            {
                if (_on && (!OnDutyAsPolice || vehicle is null))
                {
                    _on = false;
                    CloseRemote();
                }
                Hide();
                return;
            }

            var error = Unstable(vehicle);
            Update(_front, Operator.Front, vehicle, error);
            Update(_rear, Operator.Rear, vehicle, error);

            var now = Native.GetGameTimer();
            if (Settings.PlateReader && !_platesLocked && now >= _nextPlateScan)
            {
                _nextPlateScan = now + PlateScanMs;
                ScanPlate(vehicle, "front", now);
                ScanPlate(vehicle, "rear", now);
                Forget(now);
            }

            Send(false);
        }

        private bool Unstable(Vehicle own)
        {
            var heading = own.Heading;
            var turning = _lastHeading.HasValue && Math.Abs(((heading - _lastHeading.Value + 540f) % 360f) - 180f) > TurnErrorDegrees;
            _lastHeading = heading;
            return turning || !Native.IsVehicleOnAllWheels(own.Handle);
        }

        private void Update(Antenna antenna, RadarAntennaSetup setup, Vehicle own, bool error)
        {
            if (antenna.Locked) return;
            if (!setup.Xmit)
            {
                antenna.Reading = new Reading();
                return;
            }

            antenna.Reading = error ? new Reading { Error = true } : Measure(own, antenna.Sign, setup.Mode);

            var limit = Operator.FastLimit;
            var fastest = Math.Max(antenna.Reading.Target ?? 0, antenna.Reading.Fast ?? 0);
            if (Operator.FastLock && limit > 0 && fastest >= limit)
            {
                antenna.Locked = true;
                Sound("fast");
                Clock(antenna);
            }
        }

        private static void Clock(Antenna antenna)
        {
            var reading = antenna.Reading;
            if (reading.Error || reading.Target is not { } speed) return;
            var source = antenna.Sign > 0f ? SpeedClockSource.FrontRadar : SpeedClockSource.RearRadar;
            SpeedClocks.Record(source, speed, reading.Fast, null, reading.Vehicle);
        }

        private static Reading Measure(Vehicle own, float sign, string mode)
        {
            var reading = new Reading();
            var closest = Settings.Range;
            var fastest = -1f;
            var targetSpeed = -1f;
            var ownVelocity = own.Velocity;
            var forward = own.ForwardVector;

            foreach (var vehicle in World.GetAllVehicles())
            {
                if (vehicle.Handle == own.Handle || !vehicle.Exists()) continue;

                var offset = vehicle.Position - own.Position;
                var distance = offset.Length();
                if (distance > Settings.Range || distance < 2f) continue;

                offset = Vector3.Normalize(offset);
                if (Vector3.Dot(offset, forward) * sign < AntennaCone) continue;

                var velocity = vehicle.Velocity;
                var speed = velocity.Length();
                if (speed < MovingSpeed) continue;

                var same = Vector3.Dot(velocity, forward) > 0f;
                if (same != (mode == RadarOperator.Same)) continue;

                if (distance < closest)
                {
                    closest = distance;
                    targetSpeed = speed;
                    reading.Target = Settings.ToDisplaySpeed(speed);
                    reading.Vehicle = vehicle.Handle;
                    reading.Direction = Vector3.Dot(velocity - ownVelocity, offset) < 0f ? "approach" : "recede";
                }
                if (speed > fastest) fastest = speed;
            }

            if (fastest > targetSpeed && reading.Target.HasValue && Settings.ToDisplaySpeed(fastest) > reading.Target)
                reading.Fast = Settings.ToDisplaySpeed(fastest);

            return reading;
        }

        private void ScanPlate(Vehicle own, string direction, int now)
        {
            var sign = direction == "front" ? 1f : -1f;
            Vehicle? nearest = null;
            var closest = Settings.PlateReaderRange;

            foreach (var vehicle in World.GetAllVehicles())
            {
                if (vehicle.Handle == own.Handle || !vehicle.Exists()) continue;

                var offset = vehicle.Position - own.Position;
                var distance = offset.Length();
                if (distance > closest || distance < 2f) continue;

                offset = Vector3.Normalize(offset);
                if (Vector3.Dot(offset, own.ForwardVector) * sign < PlateCone) continue;

                nearest = vehicle;
                closest = distance;
            }

            if (nearest is null) return;

            var plate = StreetIdentity.PlateOf(nearest);
            if (plate.Length == 0) return;

            _plateDirection[direction] = plate;
            if (_recentPlates.TryGetValue(plate, out var seen) && now - seen < PlateMemoryMs) return;

            _recentPlates[plate] = now;
            var read = new PlateRead
            {
                Plate   = plate,
                Model   = StreetIdentity.VehicleName(nearest),
                Style   = Native.GetVehicleNumberPlateTextIndex(nearest.Handle),
                Watched = Operator.Watching(plate),
            };
            _reads[plate] = read;
            if (read.Watched)
            {
                read.Flags.Add(WatchFlag);
                Alert(read);
            }
            ClientEvents.TriggerServer(EventNames.ServerPlateRead, plate);
        }

        private void Alert(PlateRead read)
        {
            var reasons = string.Join(" · ", read.Flags.Select(flag => FlagNames.TryGetValue(flag, out var name) ? name : flag));
            ClientBrain.ShowNotification($"~r~HIT~w~ {read.Plate} · {read.Model}~n~{reasons}", Subject);
            Sound("hit");
        }

        private void Forget(int now)
        {
            foreach (var plate in _recentPlates.Where(entry => now - entry.Value >= PlateMemoryMs).Select(entry => entry.Key).ToList())
            {
                _recentPlates.Remove(plate);
                if (!_plateDirection.ContainsValue(plate)) _reads.Remove(plate);
            }
        }

        private void OnPlateRead(string json)
        {
            var check = JsonConvert.DeserializeObject<PlateCheck>(json);
            if (check is null) return;

            var key = _reads.Keys.FirstOrDefault(plate => string.Equals(plate.Replace(" ", string.Empty), check.Plate.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase));
            if (key is null) return;

            var read = _reads[key];
            read.Flags = check.Flags.ToList();
            if (read.Watched) read.Flags.Add(WatchFlag);
            read.Checked = true;
            if (!string.IsNullOrEmpty(check.Model) && check.Model != "Unknown") read.Model = check.Model;

            if (check.Flags.Count > 0) Alert(read);
            Send(true);
        }

        private object? PlatePayload(string direction)
        {
            if (!_plateDirection.TryGetValue(direction, out var plate) || !_reads.TryGetValue(plate, out var read)) return null;
            return new { read.Plate, read.Model, read.Flags, read.Checked, read.Style };
        }

        private object AntennaPayload(Antenna antenna, RadarAntennaSetup setup)
        {
            var limit = Operator.FastLimit;
            var reading = antenna.Reading;
            return new
            {
                setup.Xmit,
                setup.Mode,
                reading.Target,
                reading.Fast,
                reading.Direction,
                reading.Error,
                antenna.Locked,
                Alert = limit > 0 && Math.Max(reading.Target ?? 0, reading.Fast ?? 0) >= limit,
            };
        }

        private void Send(bool force)
        {
            var vehicle = PatrolCar();
            var op = Operator;
            var payload = JsonConvert.SerializeObject(new
            {
                Units       = Settings.Metric ? "KM/H" : "MPH",
                Patrol      = vehicle is null ? 0 : Settings.ToDisplaySpeed(vehicle.Speed),
                Front       = AntennaPayload(_front, op.Front),
                Rear        = AntennaPayload(_rear, op.Rear),
                op.FastLimit,
                op.FastLock,
                PlateReader = Settings.PlateReader,
                PlatesLocked = _platesLocked,
                Anchor      = HudAnchor.Minimap(),
                Layout      = new { op.X, op.Y, op.Scale },
                Audio       = new { op.Doppler, op.Beep },
                Plates      = new { Front = PlatePayload("front"), Rear = PlatePayload("rear") },
            }, JsonSettings);

            if (vehicle is not null) Share(vehicle, payload);
            if (!force && _shown && payload == _lastPayload) return;
            _lastPayload = payload;
            _shown = true;
            Native.SendNuiMessage("{\"screen\":\"radar\",\"type\":\"show\",\"payload\":" + payload + "}");
        }

        private void Share(Vehicle vehicle, string payload)
        {
            if (!HasPlayerPassenger(vehicle))
            {
                StopSharing();
                return;
            }

            if (_sharedVehicle?.Handle == vehicle.Handle && payload == _sharedPayload) return;
            _sharedVehicle = vehicle;
            _sharedPayload = payload;
            vehicle.State.Set(SharedKey, payload, true);
        }

        private void StopSharing()
        {
            if (_sharedVehicle is null) return;
            if (_sharedVehicle.Exists()) _sharedVehicle.State.Set(SharedKey, null, true);
            _sharedVehicle = null;
            _sharedPayload = string.Empty;
        }

        private void ShowShared(Vehicle vehicle)
        {
            object? raw = vehicle.State.Get(SharedKey);
            var shared = raw as string;
            if (string.IsNullOrEmpty(shared))
            {
                if (!_viewing) return;
                _viewing = false;
                CloseRemote();
                Hide();
                return;
            }

            var state = JObject.Parse(shared!);
            var op = Operator;
            var serializer = JsonSerializer.Create(JsonSettings);
            state["layout"] = JObject.FromObject(new { op.X, op.Y, op.Scale }, serializer);
            state["audio"] = JObject.FromObject(new { op.Doppler, op.Beep }, serializer);
            state["anchor"] = JObject.FromObject(HudAnchor.Minimap());
            state["passenger"] = true;

            _viewing = true;
            var payload = state.ToString(Formatting.None);
            if (_shown && payload == _lastPayload) return;
            _lastPayload = payload;
            _shown = true;
            Native.SendNuiMessage("{\"screen\":\"radar\",\"type\":\"show\",\"payload\":" + payload + "}");
        }

        private void Sound(string kind) =>
            Native.SendNuiMessage(JsonConvert.SerializeObject(new { screen = "radar", type = "sound", payload = new { kind, volume = Operator.Beep } }));

        private void Hide()
        {
            _lastHeading = null;
            StopSharing();
            if (!_shown) return;
            _shown = false;
            _lastPayload = string.Empty;
            _platesLocked = false;
            _plateDirection.Clear();
            Native.SendNuiMessage("{\"screen\":\"radar\",\"type\":\"hide\"}");
        }
    }
}
