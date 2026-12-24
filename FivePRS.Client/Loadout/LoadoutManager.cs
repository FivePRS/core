using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;
using FivePRS.Client.Appearance;
using FivePRS.Client.Gta;
using FivePRS.Core.Logging;

namespace FivePRS.Client.Loadout
{
    public static class LoadoutManager
    {
        private static readonly Logger Log = Logger.For("Loadout");

        private const int ComponentSlots = 12;
        private static readonly int[] PropSlots = { 0, 1, 2, 6, 7 };

        private static List<ComponentEntry>? _savedComponents;
        private static List<PropEntry>?      _savedProps;
        private static int                   _savedModel;
        private static readonly List<WeaponEntry> Issued = new();

        private const int FullArmour = 100;

        public static LoadoutDefinition? Current { get; private set; }

        public static bool IsInUniform => _savedComponents is not null;

        public static LoadoutDefinition? Outfit { get; private set; }

        public static async Task ApplyAsync(LoadoutDefinition loadout)
        {
            if (!Game.PlayerPed.Exists()) return;

            await WearAsync(loadout);
            await GiveWeaponsAsync(loadout.Weapons, true);

            Current = loadout;
            Log.Debug($"Applied loadout '{loadout.Name}'.");
        }

        public static async Task WearAsync(LoadoutDefinition outfit)
        {
            var ped = Game.PlayerPed;
            if (!ped.Exists()) return;

            if (_savedComponents is null)
                SaveAppearance(ped.Handle);
            Outfit = outfit;

            var male     = Native.IsPedMale(ped.Handle);
            var own      = male ? outfit.MalePedModel : outfit.FemalePedModel;
            var fallback = own is null && !IsFreemode(_savedModel);
            var pedModel = own ?? (fallback ? (male ? outfit.FallbackMalePedModel : outfit.FallbackFemalePedModel) : null);
            var target   = pedModel is not null ? Native.GetHashKey(pedModel) : _savedModel;

            if (target != 0 && Native.GetEntityModel(ped.Handle) != target && await ChangeModelAsync(new Model(target)))
            {
                ped = Game.PlayerPed;
                Native.SetPedDefaultComponentVariation(ped.Handle);
                if (pedModel is null) RestoreSavedClothing(ped.Handle);
                ReissueWeapons(ped.Handle);
            }

            if (fallback) return;

            var female = !Native.IsPedMale(ped.Handle);
            ApplyComponents(ped.Handle, female && outfit.FemaleComponents is not null ? outfit.FemaleComponents : outfit.Components);
            ApplyProps(ped.Handle, female && outfit.FemaleProps is not null ? outfit.FemaleProps : outfit.Props);
        }

        public static async Task RestoreClothingAsync()
        {
            var ped = Game.PlayerPed;
            if (!ped.Exists() || _savedComponents is null) return;

            if (AppearanceManager.Current is not null)
            {
                var before = Native.GetEntityModel(ped.Handle);
                ClearSavedAppearance();
                await AppearanceManager.ApplyCurrentAsync();
                if (Native.GetEntityModel(Game.PlayerPed.Handle) != before) ReissueWeapons(Game.PlayerPed.Handle);
                return;
            }

            if (_savedModel != 0 && Native.GetEntityModel(ped.Handle) != _savedModel &&
                await ChangeModelAsync(new Model(_savedModel)))
            {
                ped = Game.PlayerPed;
                ReissueWeapons(ped.Handle);
            }

            RestoreSavedClothing(ped.Handle);
            ClearSavedAppearance();
        }

        public static async Task GiveWeaponsAsync(IEnumerable<WeaponEntry> weapons, bool replace)
        {
            var ped = Game.PlayerPed.Handle;

            if (replace)
            {
                RemoveWeapons();
                await API.Delay(100);
            }

            uint current = 0;
            foreach (var entry in weapons)
            {
                GiveWeapon(ped, entry);
                if (entry.SetAsCurrent) current = entry.Hash;
            }

            if (current != 0)
                Native.SetCurrentPedWeapon(ped, current, true);
        }

        public static void GiveWeapon(WeaponEntry entry) => GiveWeapon(Game.PlayerPed.Handle, entry);

        public static bool HasWeapon(uint hash) => Native.HasPedGotWeapon(Game.PlayerPed.Handle, hash, 0);

        public static int RefillAmmo()
        {
            var ped     = Game.PlayerPed.Handle;
            var refills = 0;

            foreach (var entry in Issued.Where(e => Native.HasPedGotWeapon(ped, e.Hash, 0)))
            {
                if (Native.GetAmmoInPedWeapon(ped, entry.Hash) >= entry.Ammo) continue;

                Native.SetPedAmmo(ped, entry.Hash, entry.Ammo, false);
                refills++;
            }

            return refills;
        }

        public static void GiveArmour() => Native.SetPedArmour(Game.PlayerPed.Handle, FullArmour);

        public static void RemoveWeapons()
        {
            Native.RemoveAllPedWeapons(Game.PlayerPed.Handle, true);
            Issued.Clear();
        }

        private static void GiveWeapon(int ped, WeaponEntry entry)
        {
            if (Native.HasPedGotWeapon(ped, entry.Hash, 0))
                Native.SetPedAmmo(ped, entry.Hash, System.Math.Max(entry.Ammo, Native.GetAmmoInPedWeapon(ped, entry.Hash)), false);
            else
                Native.GiveWeaponToPed(ped, entry.Hash, entry.Ammo, false, false);

            Issued.RemoveAll(e => e.Hash == entry.Hash);
            Issued.Add(entry);
        }

        private static void ReissueWeapons(int ped)
        {
            foreach (var entry in Issued)
                Native.GiveWeaponToPed(ped, entry.Hash, entry.Ammo, false, false);
        }

        public static async Task StripAsync()
        {
            var ped = Game.PlayerPed;
            if (!ped.Exists()) return;

            RemoveWeapons();
            await RestoreClothingAsync();

            Current = null;
            Log.Debug("Loadout removed.");
        }

        private static bool IsFreemode(int model) =>
            model == Native.GetHashKey("mp_m_freemode_01") || model == Native.GetHashKey("mp_f_freemode_01");

        private static void RestoreSavedClothing(int ped)
        {
            if (_savedComponents is not null) ApplyComponents(ped, _savedComponents);
            if (_savedProps is not null) ApplyProps(ped, _savedProps);
        }

        private static void ClearSavedAppearance()
        {
            _savedComponents = null;
            _savedProps      = null;
            _savedModel      = 0;
            Outfit           = null;
        }

        private static async Task<bool> ChangeModelAsync(Model model)
        {
            if (!model.IsValid || !model.IsPed)
            {
                Log.Warn($"Model {model.Hash} is not a valid ped.");
                return false;
            }

            var changed = await Game.Player.ChangeModel(model);
            model.MarkAsNoLongerNeeded();

            if (!changed)
                Log.Warn($"Could not change the player model to {model.Hash}.");
            return changed;
        }

        private static void SaveAppearance(int ped)
        {
            _savedModel = (int)Native.GetEntityModel(ped);

            _savedComponents = new List<ComponentEntry>();
            for (var slot = 0; slot < ComponentSlots; slot++)
            {
                _savedComponents.Add(new ComponentEntry
                {
                    ComponentId = slot,
                    DrawableId  = Native.GetPedDrawableVariation(ped, slot),
                    TextureId   = Native.GetPedTextureVariation(ped, slot),
                });
            }

            _savedProps = new List<PropEntry>();
            foreach (var slot in PropSlots)
            {
                _savedProps.Add(new PropEntry
                {
                    PropId     = slot,
                    DrawableId = Native.GetPedPropIndex(ped, slot, false),
                    TextureId  = Native.GetPedPropTextureIndex(ped, slot),
                });
            }
        }

        private static void ApplyComponents(int ped, IEnumerable<ComponentEntry> components)
        {
            foreach (var comp in components)
            {
                if (Native.IsPedComponentVariationValid(ped, comp.ComponentId, comp.DrawableId, comp.TextureId))
                    Native.SetPedComponentVariation(ped, comp.ComponentId, comp.DrawableId, comp.TextureId, 0);
            }
        }

        private static void ApplyProps(int ped, IEnumerable<PropEntry> props)
        {
            foreach (var prop in props)
            {
                if (prop.DrawableId < 0)
                    Native.ClearPedProp(ped, prop.PropId, false);
                else
                    Native.SetPedPropIndex(ped, prop.PropId, prop.DrawableId, prop.TextureId, true, false);
            }
        }
    }
}
