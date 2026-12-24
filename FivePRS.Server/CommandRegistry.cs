using System;
using System.Collections.Generic;
using CitizenFX.FiveM.Server;
using CitizenFX.FiveM.Shared.Serialization;
using FivePRS.Core.Text;

namespace FivePRS.Server
{
    internal static class CommandRegistry
    {
        private delegate void CommandHandler(int source, string rawCommand);

        public static void Register(string name, Action<int, List<object>, string> handler, bool restricted) =>
            API.Commands.RegisterCommand(name, restricted, new CommandHandler(new Adapter(handler).Invoke));

        private sealed class Adapter
        {
            private readonly Action<int, List<object>, string> _handler;

            public Adapter(Action<int, List<object>, string> handler) => _handler = handler;

            public void Invoke([FromSource] int source, [FromRawCommand] string rawCommand) =>
                _handler(source, CommandLine.Arguments(rawCommand ?? string.Empty), rawCommand ?? string.Empty);
        }
    }
}
