using FivePRS.Core.Text;

namespace FivePRS.Client
{
    public static class Binds
    {
        public static string Menu     => For(KeyCommands.Menu);
        public static string Interact => For(KeyCommands.Interact);
        public static string Accept   => For(KeyCommands.Accept);
        public static string Decline  => For(KeyCommands.Decline);
        public static string EndCall  => For(KeyCommands.EndCall);
        public static string Cuff     => For(KeyCommands.Cuff);
        public static string Uncuff   => For(KeyCommands.Uncuff);
        public static string Escort   => For(KeyCommands.Escort);
        public static string TrafficStop => For(KeyCommands.TrafficStop);

        public static string For(string command) =>
            KeyMappings.Label(command) is { } key ? $"~b~[{key}]~s~" : $"~b~/{command}~s~";
    }
}
