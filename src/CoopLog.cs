using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;

namespace GrannyCoop
{
    /// <summary>
    /// Writes BepInEx/GrannyCoop.log, a timeline of everything the mod sent, received and decided. Comparing the logs
    /// of two players shows where they went out of sync. A second copy of the game gets its own file.
    /// </summary>
    public static class CoopLog
    {
        private static ManualLogSource console;
        private static StreamWriter file;

        public static void Open(ManualLogSource source)
        {
            console = source;
            for (int copy = 1; copy <= 4 && file == null; copy++)
            {
                string name = copy == 1 ? "GrannyCoop.log" : $"GrannyCoop.{copy}.log";
                try
                {
                    var stream = new FileStream(Path.Combine(Paths.BepInExRootPath, name), FileMode.Create,
                        FileAccess.Write, FileShare.Read);
                    file = new StreamWriter(stream) { AutoFlush = true };
                }
                catch (IOException) { /* Another copy of the game holds this file. */ }
            }
        }

        public static void Info(string message)
        {
            console.LogInfo(message);
            Write("INFO ", message);
        }

        public static void Warn(string message)
        {
            console.LogWarning(message);
            Write("WARN ", message);
        }

        public static void Error(string message)
        {
            console.LogError(message);
            Write("ERROR", message);
        }

        /// <summary>An engine error. BepInEx has already printed it to the console.</summary>
        internal static void Engine(string message) => Write("ENGINE", message);

        /// <summary>A synced event. Only written to the file, and only with detailed logging on.</summary>
        public static void Trace(string message)
        {
            if (CoopConfig.DetailedLog) Write("TRACE", message);
        }

        private static void Write(string level, string message)
        {
            if (file == null) return;
            lock (file) file.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {level} {message}");
        }
    }
}
