using System;
using System.IO;

namespace WifiAnalyzer.Desktop.Services
{
    /// <summary>Appends unexpected errors to %LOCALAPPDATA%\WifiAnalyzer\error.log.</summary>
    public static class ErrorLog
    {
        public static string FilePath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WifiAnalyzer", "error.log");

        public static void Write(Exception exception)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, $"{DateTime.Now:O} {exception}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never crash the app.
            }
        }
    }
}
