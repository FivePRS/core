using System;
using System.IO;
using FivePRS.Core.Logging;

namespace FivePRS.Server.Logging
{
    internal sealed class FileLogSink : ILogSink
    {
        private const int KeepDays = 14;
        private const int PruneDays = 366;

        private readonly object _gate = new();
        private readonly string _directory;
        private readonly Action<string>? _onFailure;
        private bool _failed;

        public FileLogSink(string directory, Action<string>? onFailure = null)
        {
            _directory = directory;
            _onFailure = onFailure;
        }

        public void Prune()
        {
            if (!Directory.Exists(_directory)) return;

            var newest = DateTime.Now.Date.AddDays(-KeepDays - 1);
            for (var day = 0; day < PruneDays; day++)
            {
                var file = LogPath(newest.AddDays(-day));
                try
                {
                    if (File.Exists(file)) File.Delete(file);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        public void Write(LogEntry entry)
        {
            if (_failed) return;

            var text = $"{entry.Time:yyyy-MM-dd HH:mm:ss} {Label(entry.Level),-7} {entry.Source}: {entry.Message}{Environment.NewLine}";
            if (entry.Exception is not null)
                text += entry.Exception + Environment.NewLine;

            lock (_gate)
            {
                try
                {
                    Directory.CreateDirectory(_directory);
                    File.AppendAllText(LogPath(entry.Time), text);
                }
                catch (Exception ex)
                {
                    _failed = true;
                    _onFailure?.Invoke($"Log files can't be written to {_directory} ({ex.GetType().Name}: {ex.Message}). Logging continues in the console only.");
                }
            }
        }

        private string LogPath(DateTime date) => Path.Combine(_directory, $"fiveprs-{date:yyyy-MM-dd}.log");

        private static string Label(LogLevel level) => level switch
        {
            LogLevel.Debug   => "DEBUG",
            LogLevel.Success => "OK",
            LogLevel.Warning => "WARN",
            LogLevel.Error   => "ERROR",
            _                => "INFO",
        };
    }
}
