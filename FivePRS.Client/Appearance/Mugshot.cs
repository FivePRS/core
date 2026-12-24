using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Client.Script;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client.Gta;
using Newtonsoft.Json;

namespace FivePRS.Client.Appearance
{
    public class Mugshot : IScript
    {
        private const string CapturedCallback = "fiveprsCaptured";
        private const int HeadBone = 31086;
        private const int SettleFrames = 12;
        private const int TimeoutMs = 8_000;
        private const float Distance = 1.15f;
        private const float FieldOfView = 30f;

        private static TaskCompletionSource<string>? _pending;
        private static int _requestId;

        public Mugshot()
        {
            Native.RegisterNuiCallbackType(CapturedCallback);
            API.OnNuiEvent(CapturedCallback, new Action<IDictionary<string, object>, NuiCallback>(OnCaptured));
        }

        private static void OnCaptured(IDictionary<string, object> data, NuiCallback callback)
        {
            if (data.TryGetValue("id", out var rawId) && Convert.ToInt32(rawId) == _requestId)
                _pending?.TrySetResult(data.TryGetValue("data", out var image) ? image?.ToString() ?? string.Empty : string.Empty);

            callback(new Dictionary<string, object>());
        }

        public static async Task<string?> CaptureAsync()
        {
            if (_pending is not null) return null;

            var ped  = Game.PlayerPed;
            var head = Native.GetPedBoneCoords(ped.Handle, HeadBone, 0f, 0f, 0f);
            var eye  = head + ped.ForwardVector * Distance;

            var camera = Native.CreateCamWithParams("DEFAULT_SCRIPTED_CAMERA", eye.X, eye.Y, eye.Z, 0f, 0f, 0f, FieldOfView, false, 0);
            Native.PointCamAtCoord(camera, head.X, head.Y, head.Z - 0.04f);
            Native.SetCamActive(camera, true);
            Native.RenderScriptCams(true, false, 0, true, true, 0);
            Native.FreezeEntityPosition(ped.Handle, true);

            var pending = new TaskCompletionSource<string>();
            _pending = pending;

            try
            {
                for (var i = 0; i < SettleFrames; i++)
                {
                    Native.HideHudAndRadarThisFrame();
                    await API.Delay(0);
                }

                Native.SendNuiMessage(JsonConvert.SerializeObject(new { fiveprsCapture = ++_requestId }));

                var deadline = Native.GetGameTimer() + TimeoutMs;
                while (!pending.Task.IsCompleted && Native.GetGameTimer() < deadline)
                {
                    Native.HideHudAndRadarThisFrame();
                    await API.Delay(0);
                }

                return pending.Task.IsCompleted && pending.Task.Result.Length > 0 ? pending.Task.Result : null;
            }
            finally
            {
                _pending = null;
                Native.RenderScriptCams(false, false, 0, true, true, 0);
                Native.DestroyCam(camera, false);
                Native.FreezeEntityPosition(ped.Handle, false);
            }
        }
    }
}
