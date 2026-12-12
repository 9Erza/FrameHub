using System;

namespace FrameHub.Core.Logging
{
    public interface ILogger : IDisposable
    {
        LogLevel LogLevel { get; set; }

        void Debug(string message);
        void Info(string message);
        void Warn(string message);
        void Error(string message, Exception? ex = null);
        void Fatal(string message, Exception? ex = null);
        void LogException(Exception ex);
    }
}
