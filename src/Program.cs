using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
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
        InstallErrorHandlers();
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

    /// <summary>
    /// Ultima rete di sicurezza: un errore non previsto viene scritto nel registro e spiegato, invece di chiudere
    /// l'app senza dire nulla.
    /// </summary>
    private static void InstallErrorHandlers()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            ErrorDialog.Show(Form.ActiveForm, "Errore imprevisto", e.Exception,
                "L'operazione non è stata completata; l'app resta aperta.");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString());
            ErrorLog.Write("Errore non gestito" + (e.IsTerminating ? " (l'app viene chiusa)" : ""), ex);
            if (e.IsTerminating)
                MessageBox.Show("Desktop Monitor si è chiuso per un errore imprevisto:\n" + ex.Message +
                                "\n\nI dettagli sono in " + ErrorLog.FilePath, "Desktop Monitor",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ErrorLog.Write("Errore in un'attività in background", e.Exception);
            e.SetObserved();
        };
    }

    private static int ConnectFromCommandLine(string key)
    {
        ConnectionStore store;
        try { store = ConnectionStore.Load(); }
        catch (Exception ex)
        {
            ErrorDialog.Show(null, "Connessioni non lette", ex, "Impossibile leggere %APPDATA%\\DesktopMonitor\\connections.json.");
            return 1;
        }
        Theme.Set(store.Dial);
        var conn = store.Connections.FirstOrDefault(c => c.Id.Equals(key, StringComparison.OrdinalIgnoreCase))
                ?? store.Connections.FirstOrDefault(c => c.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (conn == null)
        {
            ErrorDialog.ShowInfo(null, "Connessione non trovata", new ErrorInfo(
                $"La connessione \"{key}\" non esiste più.",
                "Se l'hai rinominata o eliminata, ricrea il collegamento sul desktop dall'app."));
            return 1;
        }
        // finestrella con i passi: si chiude da sola quando la sessione è avviata
        using var window = new ConnectWindow(store, conn);
        Application.Run(window);
        return window.ExitCode;
    }
}
