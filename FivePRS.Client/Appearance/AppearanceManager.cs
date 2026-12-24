using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared.Script;
using FivePRS.Client.Gta;
using FivePRS.Client.Loadout;
using FivePRS.Core.Civilian;
using FivePRS.Core.Config;
using FivePRS.Core.Events;
using FivePRS.Core.Logging;
using Newtonsoft.Json;

namespace FivePRS.Client.Appearance
{
    public class AppearanceManager : IScript
    {
        private const int CheckIntervalMs = 250;
        private const int ModelTimeoutMs = 10_000;

        private static readonly Logger Log = Logger.For("Appearance");

        private static string _currentJson = string.Empty;
        private static bool _applying;
        private static bool _stale;
        private static int _appliedPed;

        public static CharacterAppearance? Current { get; private set; }

        public static int CharacterId { get; private set; }

        public AppearanceManager()
        {
            API.OnNetEvent(EventNames.ClientAppearance, new Action<int, string>(OnAppearance));
            Ticks.Add(KeepAppliedAsync);
        }

        public static IEnumerable<string> AllowedStandardModels => ConfigManager.Settings.Creator.AllowedStandardModels;

        private static void OnAppearance(int characterId, string json)
        {
            CharacterId = characterId;
            if (json == _currentJson) return;

            _currentJson = json;
            Current = json.Length == 0
                ? null
                : AppearanceRules.Sanitize(JsonConvert.DeserializeObject<CharacterAppearance>(json), AllowedStandardModels);
            _stale = true;
        }

        private async Task KeepAppliedAsync()
        {
            await API.Delay(CheckIntervalMs);
            if (Current is null || _applying || LoadoutManager.IsInUniform || CharacterCreator.IsOpen) return;

            var ped = Game.PlayerPed;
            if (!ped.Exists() || ped.IsDead || Native.GetIsLoadingScreenActive() || Native.IsPlayerSwitchInProgress()) return;

            var wearing = Native.GetEntityModel(ped.Handle) == Native.GetHashKey(Current.Model);
            if (!_stale && ped.Handle == _appliedPed && wearing) return;

            Log.Debug($"Applying {Current.Model} to ped {ped.Handle} (stale {_stale}, last ped {_appliedPed}, model matches {wearing}).");
            _stale = false;
            await ApplyAsync(Current);
        }

        public static Task ApplyCurrentAsync() => Current is null ? Task.FromResult(0) : ApplyAsync(Current);

        public static async Task ApplyAsync(CharacterAppearance appearance)
        {
            _applying = true;
            try
            {
                if (await ApplyToPedAsync(appearance))
                    _appliedPed = Game.PlayerPed.Handle;
                else
                    Log.Debug($"Couldn't change the player model to {appearance.Model}; trying again shortly.");
            }
            finally
            {
                _applying = false;
            }
        }

        private static async Task<bool> ApplyToPedAsync(CharacterAppearance appearance)
        {
            if (!await SetModelAsync(appearance.Model)) return false;
            var ped = Game.PlayerPed.Handle;

            if (appearance.IsFreemode)
            {
                var blend = appearance.HeadBlend;
                Native.SetPedHeadBlendData(ped, blend.ShapeFirst, blend.ShapeSecond, 0, blend.SkinFirst, blend.SkinSecond, 0,
                    blend.ShapeMix, blend.SkinMix, 0f, false);

                for (var i = 0; i < appearance.FaceFeatures.Count; i++)
                    Native.SetPedFaceFeature(ped, i, appearance.FaceFeatures[i]);

                foreach (var overlay in appearance.Overlays)
                    ApplyOverlay(ped, overlay);

                Native.SetPedEyeColor(ped, appearance.EyeColor);
            }

            foreach (var item in appearance.Components)
            {
                if (Native.IsPedComponentVariationValid(ped, item.Slot, item.Drawable, item.Texture))
                    Native.SetPedComponentVariation(ped, item.Slot, item.Drawable, item.Texture, 0);
            }

            foreach (var prop in appearance.Props)
            {
                if (prop.Drawable < 0)
                    Native.ClearPedProp(ped, prop.Slot, false);
                else
                    Native.SetPedPropIndex(ped, prop.Slot, prop.Drawable, Math.Max(0, prop.Texture), true, false);
            }

            if (appearance.IsFreemode)
                Native.SetPedHairColor(ped, appearance.HairColor, appearance.HairHighlight);

            return true;
        }

        public static void ApplyOverlay(int ped, HeadOverlay overlay)
        {
            Native.SetPedHeadOverlay(ped, overlay.Index, overlay.Style < 0 ? 255 : overlay.Style, overlay.Opacity);

            var colorType = OverlayColorType(overlay.Index);
            if (colorType != 0)
                Native.SetPedHeadOverlayColor(ped, overlay.Index, colorType, overlay.Color, overlay.SecondColor);
        }

        public static int OverlayColorType(int index) => index switch
        {
            1 or 2 or 10 => 1,
            5 or 8       => 2,
            _            => 0,
        };

        public static async Task<bool> SetModelAsync(string modelName)
        {
            var hash = (uint)Native.GetHashKey(modelName);
            if (Native.GetEntityModel(Game.PlayerPed.Handle) == (int)hash) return true;

            var model = new Model((int)hash);
            if (!model.IsValid || !model.IsPed) return false;

            model.Request();
            var deadline = Native.GetGameTimer() + ModelTimeoutMs;
            while (!model.IsLoaded && Native.GetGameTimer() < deadline)
                await API.Delay(0);

            var changed = await Game.Player.ChangeModel(model);
            model.MarkAsNoLongerNeeded();
            if (changed) Native.SetPedDefaultComponentVariation(Game.PlayerPed.Handle);
            return changed;
        }

        public static CharacterAppearance Capture()
        {
            var ped   = Game.PlayerPed.Handle;
            var model = Native.GetEntityModel(ped);
            var name  = new[] { AppearanceRules.MaleFreemode, AppearanceRules.FemaleFreemode }
                .Concat(AllowedStandardModels)
                .FirstOrDefault(m => Native.GetHashKey(m) == model);

            var appearance = new CharacterAppearance { Model = name ?? AppearanceRules.MaleFreemode };
            if (name is null) return appearance;

            appearance.FaceFeatures = Enumerable.Repeat(0f, AppearanceRules.FaceFeatureCount).ToList();
            appearance.Components = Enumerable.Range(0, AppearanceRules.ComponentCount)
                .Select(slot => new ClothingItem
                {
                    Slot     = slot,
                    Drawable = Native.GetPedDrawableVariation(ped, slot),
                    Texture  = Native.GetPedTextureVariation(ped, slot),
                })
                .ToList();
            appearance.Props = AppearanceRules.PropSlots
                .Select(slot => new ClothingItem
                {
                    Slot     = slot,
                    Drawable = Native.GetPedPropIndex(ped, slot, false),
                    Texture  = Native.GetPedPropTextureIndex(ped, slot),
                })
                .ToList();
            appearance.HairColor = Math.Max(0, Native.GetPedHairColor(ped));
            appearance.HairHighlight = Math.Max(0, Native.GetPedHairHighlightColor(ped));
            return appearance;
        }
    }
}
