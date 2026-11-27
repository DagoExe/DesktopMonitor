using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DesktopMonitor;

internal static class Program
{
    /// <summary>
    /// Identità dell'app per la barra delle applicazioni. Senza questa, Windows associa la finestra a un
    /// qualsiasi collegamento che punta all'eseguibile (es. quelli delle connessioni sul desktop)
    /// e ne usa nome e icona.
    /// </summary>
    public const string AppId = "DesktopMonitor.App";

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string appId);

    [STAThread]
    private static int Main(string[] args)
    {
        try { SetCurrentProcessExplicitAppUserModelID(AppId); } catch { }
        ApplicationConfiguration.Initialize();

        // Uso da riga di comando (collegamenti sul desktop):
        //   "Desktop Monitor.exe" --connect "<nome o id>"
        int idx = Array.FindIndex(args, a => a.Equals("--connect", StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            if (idx + 1 >= args.Length)
            {
                MessageBox.Show("Uso: \"Desktop Monitor.exe\" --connect \"<nome connessione>\"", "Desktop Monitor");
                return 2;
            }
            return ConnectFromCommandLine(args[idx + 1]);
        }

        Application.Run(new MainForm());
        return 0;
    }

    private static int ConnectFromCommandLine(string key)
    {
        try
        {
            var store = ConnectionStore.Load();
            Theme.Set(store.Dial);
            var conn = store.Connections.FirstOrDefault(c => c.Id.Equals(key, StringComparison.OrdinalIgnoreCase))
                    ?? store.Connections.FirstOrDefault(c => c.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (conn == null)
            {
                ThemedDialog.Info(null, "Desktop Monitor", $"Connessione \"{key}\" non trovata.");
                return 1;
            }
            var monitors = MonitorDetector.Detect();
            Launcher.Connect(store, conn, monitors.Monitors);
            return 0;
        }
        catch (Exception ex)
        {
            ThemedDialog.Info(null, "Desktop Monitor", ex.Message);
            return 1;
        }
    }
}
