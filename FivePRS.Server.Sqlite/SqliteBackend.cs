using FivePRS.Core.Logging;

namespace FivePRS.Server.Database
{
    public sealed class SqliteBackend : IDatabaseBackend
    {
        private static readonly Logger Log = Logger.For("Database");

        public IDatabaseProvider Open(string serverDirectory, string dbPath)
        {
            var nativePath = SqliteNativeLoader.Load(serverDirectory);
            Log.Debug($"Native SQLite loaded from {nativePath}.");
            return new SQLiteProvider(dbPath);
        }
    }
}
