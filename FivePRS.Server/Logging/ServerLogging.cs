using System;
using System.IO;
using CitizenFX.FiveM.Server;
using FivePRS.Core.Logging;

namespace FivePRS.Server.Logging
{
    internal static class ServerLogging
    {
        public static void Start(string resourcePath)
        {
            Logger.DebugEnabled = string.Equals(Native.GetConvar("fiveprs_debug", "false"), "true", StringComparison.OrdinalIgnoreCase);

            var file = new FileLogSink(Path.Combine(resourcePath, "data", "logs"), message => API.Log.Warn(message));
            file.Prune();

            Logger.ClearSinks();
            Logger.AddSink(new ConsoleSink(message => API.Log.Info(message), "Full error details are saved in data/logs."));
            Logger.AddSink(file);
        }
    }
}
