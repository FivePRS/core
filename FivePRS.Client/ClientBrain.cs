using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client.Agency;
using FivePRS.Client.App;
using FivePRS.Client.Arrest;
using FivePRS.Client.Callouts;
using FivePRS.Client.Gta;
using FivePRS.Core.Config;
using FivePRS.Core.Events;
using FivePRS.Core.Logging;
using FivePRS.Core.Models;
using FivePRS.Core.Text;
using Newtonsoft.Json;

namespace FivePRS.Client
{
    public class ClientBrain : IScript
    {
        private static readonly Logger Log = Logger.For("Client");

        public static PlayerData LocalPlayerData { get; private set; } = new();

        public ClientBrain()
        {
            SafeSynchronizationContext.Install();
            Logger.DebugEnabled = string.Equals(Native.GetConvar("fiveprs_debug", "false"), "true", StringComparison.OrdinalIgnoreCase);
            Logger.ClearSinks();
            Logger.AddSink(new ConsoleSink(message => API.Log.Info(message), "Add setr fiveprs_debug true to server.cfg for full error details."));

            var res = Native.GetCurrentResourceName();
            ConfigManager.LoadAll(path => Native.LoadResourceFile(res, path));

            API.OnNetEvent(EventNames.ClientReceivePlayerData, new Action<string>(OnReceivePlayerData));
            API.OnNetEvent(EventNames.ClientDutyStatusChanged, new Action<bool, int>(OnDutyStatusChanged));
            API.OnNetEvent(EventNames.ClientCalloutOffered, new Action<string>(OnCalloutOffered));
            API.OnNetEvent(EventNames.ClientRankedUp, new Action<int>(OnRankedUp));
            API.OnNetEvent(EventNames.ClientEndCallout, new Action(() => CalloutDispatcher.EndCalloutPressed = true));
            API.OnEvent("onClientResourceStop", new Action<string>(OnResourceStop));

            CommandRegistry.Register(KeyCommands.Accept, new Action<int, List<object>, string>((_, __, ___) =>
            {
                CalloutDispatcher.AcceptPressed = true;
            }), false);
            CommandRegistry.Register(KeyCommands.Decline, new Action<int, List<object>, string>((_, __, ___) =>
            {
                CalloutDispatcher.DeclinePressed = true;
            }), false);
            CommandRegistry.Register(KeyCommands.EndCall, new Action<int, List<object>, string>((_, __, ___) =>
            {
                CalloutDispatcher.EndCalloutPressed = true;
            }), false);

            CommandRegistry.Register(KeyCommands.Cuff, new Action<int, List<object>, string>(async (_, __, ___) =>
            {
                await ArrestManager.TryCuffNearestAsync();
            }), false);
            CommandRegistry.Register(KeyCommands.Uncuff, new Action<int, List<object>, string>((_, __, ___) =>
            {
                ArrestManager.Uncuff();
            }), false);
            CommandRegistry.Register(KeyCommands.Escort, new Action<int, List<object>, string>(async (_, __, ___) =>
            {
                if (ArrestManager.IsEscorted && !Game.PlayerPed.IsInVehicle())
                {
                    await ArrestManager.TakeOutOfVehicleAsync();
                    return;
                }

                var vehicle = Game.PlayerPed.CurrentVehicle;
                if (vehicle == null || !vehicle.Exists())
                {
                    ShowNotification("~r~You must be inside a vehicle to escort a suspect.");
                    return;
                }
                await ArrestManager.EscortToVehicleAsync(vehicle);
            }), false);
            CommandRegistry.Register("er_profile", new Action<int, List<object>, string>((_, __, ___) =>
            {
                if (!DutyPanel.IsLoaded)
                {
                    ShowNotification("~r~Your profile hasn't loaded yet. Try again in a moment.");
                    return;
                }

                var d = LocalPlayerData;
                var agency = ConfigManager.Territories.FindAgency(d.Agency)?.Name ?? ConfigManager.DisplayName(d.Department);
                ShowNotification(
                    $"~b~{d.Name}~w~ | {agency} | {d.RankName()}~n~~g~" +
                    (!d.UsesXp ? ConfigManager.DisplayName(d.Department) : d.Ladder().IsTop(d.Rank) ? "Top rank" : $"XP: {d.XP} / {d.Ladder().XpToNext(d.Rank)}"));
            }), false);
            CommandRegistry.Register("er_help", new Action<int, List<object>, string>((_, __, ___) =>
            {
                ShowNotification(
                    "~y~FivePRS Commands~w~~n~" +
                    "~b~/fiveprs~w~ — Open the FivePRS menu (duty, dispatch and more)~n~" +
                    "~b~/er_profile~w~ — View rank and XP~n~" +
                    "~b~/er_accept_call~w~ — Accept incoming callout~n~" +
                    "~b~/er_decline~w~ — Decline incoming callout~n~" +
                    "~b~/er_end_callout~w~ — End active callout~n~" +
                    "~b~/er_calls~w~ — List active calls~n~" +
                    "~b~/er_attach [id]~w~ — Respond as backup~n~" +
                    "~b~/backup [2|3] [npc|players]~w~ — Request backup; /backup cancel to stand down~n~" +
                    "~b~/er_status [available|busy]~w~ — Set unit status~n~" +
                    "~b~/er_aicallouts~w~ — Turn AI callouts on or off~n~" +
                    "~b~/er_cuff~w~ — Cuff nearest suspect~n~" +
                    "~b~/er_uncuff~w~ — Release cuffed suspect~n~" +
                    "~b~/er_escort~w~ — Place suspect in your vehicle~n~" +
                    "~b~/fprs_coords [armory|locker|garage|parking]~w~ — Copy your position for stations.json");
            }), false);

            KeyMappings.Register(KeyCommands.Accept,  "FivePRS: Accept callout",            "Y");
            KeyMappings.Register(KeyCommands.Decline, "FivePRS: Decline callout",           "N");
            KeyMappings.Register(KeyCommands.EndCall, "FivePRS: End active callout",        "END");
            KeyMappings.Register(KeyCommands.Cuff,    "FivePRS: Cuff nearest suspect",      "G");
            KeyMappings.Register(KeyCommands.Uncuff,  "FivePRS: Release cuffed suspect",    "");
            KeyMappings.Register(KeyCommands.Escort,  "FivePRS: Escort suspect to vehicle", "H");
            KeyMappings.Register("er_profile",     "FivePRS: View rank and XP",            "F6");
            KeyMappings.Register("er_help",        "FivePRS: Show command list",           "");

            API.Exports.Local.Set("getState", new Func<IDictionary<string, object>>(PublicState.Build));

            Ticks.Add(WaitForSpawnTick);
            Ticks.Add(DrawHelpTick);

            CreateNotificationLogo(res, ConfigManager.Settings.Branding.NotificationLogo);
        }

        private async Task WaitForSpawnTick()
        {
            if (Game.PlayerPed.Exists() && Game.PlayerPed.Handle != 0)
            {
                Ticks.Remove(WaitForSpawnTick);
                ClientEvents.TriggerServer(EventNames.ServerPlayerConnected);
            }
            await API.Delay(500);
        }

        private void OnReceivePlayerData(string json)
        {
            try
            {
                var data = JsonConvert.DeserializeObject<PlayerData>(json);
                if (data is null) return;

                LocalPlayerData = data;
                Log.Debug($"Profile loaded: {data.Name}, {data.RankName()}, {data.Department}.");
            }
            catch (Exception ex)
            {
                Log.Error("Could not read player data", ex);
            }
        }

        private void OnDutyStatusChanged(bool isOnDuty, int departmentId)
        {
            LocalPlayerData.IsOnDuty   = isOnDuty;
            LocalPlayerData.Department = (Department)departmentId;

            ClientEvents.TriggerLocal(EventNames.LocalDutyChanged, isOnDuty, departmentId);
        }

        private void OnRankedUp(int newRank)
        {
            LocalPlayerData.Rank = newRank;
            ShowNotification($"~g~Promoted!~w~ You are now {LocalPlayerData.RankName()}.");
        }

        private void OnCalloutOffered(string calloutJson)
        {
            try
            {
                _ = JsonConvert.DeserializeObject<CalloutData>(calloutJson)
                    ?? throw new InvalidOperationException("Callout JSON was null after deserialisation.");

                ClientEvents.TriggerLocal(EventNames.LocalCalloutReceived, calloutJson);
            }
            catch (Exception ex)
            {
                Log.Warn("Discarded a malformed callout payload", ex);
            }
        }

        private static async void CreateNotificationLogo(string resource, string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            _logoDui = Native.CreateDui($"nui://{resource}/nui/dui-image.html#{url}", NotificationLogoSize, NotificationLogoSize);

            var until = Native.GetGameTimer() + DuiTimeoutMs;
            while (!Native.IsDuiAvailable(_logoDui))
            {
                if (Native.GetGameTimer() > until)
                {
                    Log.Warn($"The notification logo didn't load from {url}.");
                    return;
                }

                await API.Delay(100);
            }

            var name = $"fiveprs_logo_{Native.GetGameTimer()}";
            var txd = Native.CreateRuntimeTxd(name);
            Native.CreateRuntimeTextureFromDuiHandle(txd, name, Native.GetDuiHandle(_logoDui));
            _logoTxd = name;
            Log.Debug("Notification logo ready.");
        }

        private void OnResourceStop(string resourceName)
        {
            if (resourceName != Native.GetCurrentResourceName() || _logoDui == 0) return;

            Native.DestroyDui(_logoDui);
            _logoDui = 0;
        }

        public static void ShowNotification(string message, string? subject = null)
        {
            var body = message;
            if (subject is null)
            {
                var split = message.IndexOf(SubjectSeparator, StringComparison.Ordinal);
                subject = split > 0 ? message.Substring(0, split) : string.Empty;
                if (split > 0) body = message.Substring(split + SubjectSeparator.Length);
            }

            Native.SetNotificationTextEntry(LongTextEntry);
            AddLongText(body);
            Native.SetNotificationMessage(_logoTxd, _logoTxd, false, 0, NotificationSender, subject);
            Native.DrawNotification(false, true);
        }

        public static void ShowHelp(string message, int durationMs)
        {
            _helpText  = message;
            _helpUntil = Native.GetGameTimer() + Math.Max(durationMs, MinHelpDurationMs);
        }

        private Task DrawHelpTick()
        {
            if (_helpText is null) return API.Delay(50);

            if (Native.GetGameTimer() > _helpUntil)
            {
                _helpText = null;
                return API.Delay(50);
            }

            Native.BeginTextCommandDisplayHelp(LongTextEntry);
            AddLongText(_helpText);
            Native.EndTextCommandDisplayHelp(0, false, false, -1);
            return Task.FromResult(0);
        }

        private const string LongTextEntry = "CELL_EMAIL_BCON";
        private const string NotificationSender = "~b~FivePRS";
        private const int NotificationLogoSize = 128;
        private const int DuiTimeoutMs = 15_000;
        private const string SubjectSeparator = " | ";
        private const int MinHelpDurationMs = 100;

        private static int _logoDui;
        private static string _logoTxd = string.Empty;
        private static string? _helpText;
        private static int _helpUntil;

        private static void AddLongText(string text)
        {
            foreach (var part in GameText.SplitComponents(text))
                Native.AddTextComponentSubstringPlayerName(part);
        }
    }
}
