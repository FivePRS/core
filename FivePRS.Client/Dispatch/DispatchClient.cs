using System;
using System.Collections.Generic;
using System.Linq;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client.Gta;
using FivePRS.Core.Config;
using FivePRS.Core.Events;
using FivePRS.Core.Logging;
using FivePRS.Core.Models;
using FivePRS.Core.Text;
using Newtonsoft.Json;

namespace FivePRS.Client.Dispatch
{
    public class DispatchClient : IScript
    {
        private static readonly Logger Log = Logger.For("Dispatch");

        public static DispatchSnapshot Snapshot { get; private set; } = new();

        public static event Action? SnapshotUpdated;

        public static UnitInfo? LocalUnit =>
            Snapshot.Units.FirstOrDefault(u => u.ServerId == Game.Player.ServerId);

        private string? _lastCallId;

        public DispatchClient()
        {
            API.OnNetEvent(EventNames.ClientDispatchSnapshot, new Action<string>(OnSnapshot));
            API.OnNetEvent(EventNames.ClientNotify, new Action<string>(message => ClientBrain.ShowNotification(message)));
            API.OnEvent(EventNames.LocalDutyChanged, new Action<bool, int>(OnDutyChanged));

            CommandRegistry.Register("er_calls",  new Action<int, List<object>, string>(OnCallsCommand),  false);
            CommandRegistry.Register("er_attach", new Action<int, List<object>, string>(OnAttachCommand), false);
            CommandRegistry.Register("er_status", new Action<int, List<object>, string>(OnStatusCommand), false);
            CommandRegistry.Register(KeyCommands.AiCallouts, new Action<int, List<object>, string>((_, __, ___) => AiCallouts.Toggle()), false);
            KeyMappings.Register(KeyCommands.AiCallouts, "FivePRS: Toggle AI callouts", "");
        }

        private void OnSnapshot(string json)
        {
            try
            {
                Snapshot = JsonConvert.DeserializeObject<DispatchSnapshot>(json) ?? new DispatchSnapshot();
            }
            catch (Exception ex)
            {
                Log.Warn("Discarded a malformed dispatch snapshot", ex);
                return;
            }

            var callId = LocalUnit?.CallId;
            if (callId is not null && callId != _lastCallId)
            {
                var call = Snapshot.Calls.FirstOrDefault(c => c.Id == callId);
                if (call is not null && call.PrimaryUnit != Game.Player.ServerId && (call.X != 0f || call.Y != 0f))
                    Native.SetNewWaypoint(call.X, call.Y);
            }
            _lastCallId = callId;

            SnapshotUpdated?.Invoke();
        }

        private void OnDutyChanged(bool isOnDuty, int departmentId)
        {
            if (isOnDuty)
            {
                AiCallouts.Restore();
                return;
            }

            Snapshot    = new DispatchSnapshot();
            _lastCallId = null;
            SnapshotUpdated?.Invoke();
        }

        private static void OnCallsCommand(int source, List<object> args, string raw)
        {
            if (LocalUnit is null)
            {
                ClientBrain.ShowNotification("~r~You must be on duty to view active calls.");
                return;
            }

            if (Snapshot.Calls.Count == 0)
            {
                ClientBrain.ShowNotification("No active calls.", "~y~Dispatch");
                return;
            }

            var lines = Snapshot.Calls.Select(call =>
            {
                var callsigns = call.Units
                    .Select(id => Snapshot.Units.FirstOrDefault(u => u.ServerId == id)?.Callsign)
                    .Where(c => c is not null);
                var territory = ConfigManager.Territories.FindTerritory(call.Territory)?.Name;
                var area      = territory is null ? string.Empty : $" {territory}";
                return $"~y~#{call.Id}~w~ {call.Name} (Code {(int)call.Priority}){area} ~b~{string.Join(", ", callsigns)}";
            });

            ClientBrain.ShowNotification(string.Join("~n~", lines), "~y~Active calls");
        }

        private static void OnAttachCommand(int source, List<object> args, string raw)
        {
            var callId = args.Count == 1 ? args[0]?.ToString()?.Trim().TrimStart('#') : null;
            if (callId is null || callId.Length == 0)
            {
                ClientBrain.ShowNotification("~r~Usage: ~w~/er_attach [call id]");
                return;
            }

            ClientEvents.TriggerServer(EventNames.ServerAttachToCall, callId);
        }

        private static void OnStatusCommand(int source, List<object> args, string raw)
        {
            var input  = args.Count == 1 ? args[0]?.ToString()?.Trim() : null;
            var status = string.Equals(input, "available", StringComparison.OrdinalIgnoreCase) ? UnitStatus.Available
                : string.Equals(input, "busy", StringComparison.OrdinalIgnoreCase) ? UnitStatus.Busy
                : (UnitStatus?)null;
            if (status is null)
            {
                ClientBrain.ShowNotification("~r~Usage: ~w~/er_status [available|busy]");
                return;
            }

            ClientEvents.TriggerServer(EventNames.ServerSetUnitStatus, (int)status.Value);
        }
    }
}
