using System;
using System.Threading.Tasks;
using CitizenFX.FiveM.Client;

namespace FivePRS.Client.Gta
{
    public static class Game
    {
        private static Ped? _playerPed;
        private static Player? _player;

        public static Ped PlayerPed
        {
            get
            {
                var handle = Native.PlayerPedId();
                if (_playerPed is null || _playerPed.Handle != handle)
                    _playerPed = new Ped(handle);
                return _playerPed;
            }
        }

        public static Player Player
        {
            get
            {
                var handle = Native.PlayerId();
                if (_player is null || _player.Handle != handle)
                    _player = new Player(handle);
                return _player;
            }
        }
    }

    public sealed class Player
    {
        private StateBagView? _state;

        public Player(int handle) => Handle = handle;

        public int Handle { get; }

        public int ServerId => Native.GetPlayerServerId(Handle);

        public StateBagView State => _state ??= new StateBagView(() => API.Players.GetOrCreate(Handle)!.State);

        public async Task<bool> ChangeModel(Model model)
        {
            if (!model.IsInCdImage || !model.IsPed) return false;
            if (!await model.Request(1_000)) return false;

            Native.SetPlayerModel(Handle, (uint)model);
            model.MarkAsNoLongerNeeded();
            return true;
        }
    }

    public sealed class StateBagView
    {
        private readonly Func<StateBag> _bag;

        internal StateBagView(Func<StateBag> bag) => _bag = bag;

        public object? this[string key]
        {
            get => Get(key);
            set => Set(key, value, false);
        }

        public object? Get(string key)
        {
            var bag = _bag();
            return bag.HasKey(key) && bag.TryGet(key, out object? value) ? value : null;
        }

        public void Set(string key, object? value, bool replicated) => _bag().Set(key, value, replicated);
    }
}
