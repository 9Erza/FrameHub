namespace FrameHub.Core.Logging
{
    /// <summary>
    /// Log levels ordered from most verbose to most severe.
    /// </summary>
    public sealed class LogLevel
    {
        private static readonly string[] EnglishNames = { "Debug", "Info", "Warn", "Error", "Fatal" };

        public static readonly LogLevel Debug = new LogLevel(0, EnglishNames[0]);
        public static readonly LogLevel Info = new LogLevel(1, EnglishNames[1]);
        public static readonly LogLevel Warn = new LogLevel(2, EnglishNames[2]);
        public static readonly LogLevel Error = new LogLevel(3, EnglishNames[3]);
        public static readonly LogLevel Fatal = new LogLevel(4, EnglishNames[4]);

        private LogLevel(int level, string name)
        {
            Level = level;
            Name = name;
        }

        public string Name { get; }
        public int Level { get; }

        /// <summary>
        /// Returns true when an incoming log message should be written for the current minimum level.
        /// Example: current Info allows Info/Warn/Error/Fatal but blocks Debug.
        /// </summary>
        public bool IsEnabled(LogLevel other) => other.Level >= Level;

        public static LogLevel FromValue(int value)
        {
            return value switch
            {
                0 => Debug,
                1 => Info,
                2 => Warn,
                3 => Error,
                4 => Fatal,
                _ => Info
            };
        }

    }
}
