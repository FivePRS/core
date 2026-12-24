using System.Collections;
using System.Collections.Generic;
using CitizenFX.FiveM.Server;
using CitizenFX.FiveM.Server.Entities;

namespace FivePRS.Server
{
    public partial class ServerBrain
    {
        private const int AllClients = -1;

        private static readonly PlayerList Players = new();

        private static void TriggerClientEvent(Player? player, string eventName, params object?[] args)
        {
            if (player is not null)
                API.EmitClient(player.Handle, eventName, args!);
        }

        private static void TriggerClientEvent(string eventName, params object?[] args) =>
            API.EmitClient(AllClients, eventName, args!);

        private static string? GetIdentifier(Player player, string type)
        {
            var identifier = Native.GetPlayerIdentifierByType(player.StrHandle, type);
            if (string.IsNullOrEmpty(identifier)) return null;

            var separator = identifier.LastIndexOf(':');
            return separator >= 0 ? identifier.Substring(separator + 1) : identifier;
        }

        private sealed class PlayerList : IEnumerable<Player>
        {
            public Player? this[int id]
            {
                get
                {
                    if (id <= 0) return null;
                    var player = API.Players.GetOrCreate(id);
                    return player is not null && player.Exists ? player : null;
                }
            }

            public IEnumerator<Player> GetEnumerator() => API.Players.All.GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
