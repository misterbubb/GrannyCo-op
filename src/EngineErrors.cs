using System.Collections.Generic;
using BepInEx.Logging;

namespace GrannyCoop
{
    /// <summary>
    /// Copies Unity's errors into the mod's log with a timestamp. Repeated errors are counted instead of written
    /// every time.
    /// </summary>
    internal sealed class EngineErrors : ILogListener
    {
        private const string EngineSource = "Unity";
        private readonly Dictionary<string, int> seen = new Dictionary<string, int>();

        public LogLevel LogLevelFilter => LogLevel.Error | LogLevel.Fatal;

        public static void Listen() => Logger.Listeners.Add(new EngineErrors());

        public void LogEvent(object sender, LogEventArgs entry)
        {
            if (entry.Source?.SourceName != EngineSource || (entry.Level & LogLevelFilter) == 0) return;
            string text = entry.Data?.ToString() ?? string.Empty;
            int times;
            lock (seen)
            {
                seen.TryGetValue(text, out times);
                seen[text] = ++times;
            }
            if (times == 1) CoopLog.Engine(text.Trim());
            else if (times % 10 == 0 && IsRound(times))
                CoopLog.Engine($"{times} times by now: {text.Split('\n')[0].Trim()}");
        }

        public void Dispose() { }

        /// <summary>True for 10, 100, 1000 and so on.</summary>
        private static bool IsRound(int number)
        {
            while (number % 10 == 0) number /= 10;
            return number == 1;
        }
    }
}
