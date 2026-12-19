using System;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace WifiAnalyzer.Desktop.Services
{
    /// <summary>UI interactions the view model needs, kept behind an interface (MVVM).</summary>
    public interface IDialogService
    {
        /// <summary>Returns the chosen file path, or null if the user cancelled.</summary>
        string? AskCsvPath(string suggestedName);

        void OpenLocationSettings();

        string? AskSavePath(string suggestedName, string filter);

        string? AskOpenPath(string filter);
    }

    public sealed class DialogService : IDialogService
    {
        public string? AskCsvPath(string suggestedName)
        {
            var dialog = new SaveFileDialog
            {
                FileName = suggestedName,
                DefaultExt = ".csv",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*"
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        public string? AskSavePath(string suggestedName, string filter)
        {
            var dialog = new SaveFileDialog { FileName = suggestedName, Filter = filter };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        public string? AskOpenPath(string filter)
        {
            var dialog = new OpenFileDialog { Filter = filter };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        public void OpenLocationSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:privacy-location") { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                ErrorLog.Write(ex);
            }
        }
    }
}
