using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace CornDownloader
{
    static class program
    {
        private const string mutexName = @"Global\CornSystems.CornDownloader.SingleInstance";
        private const string activateEventName = @"Global\CornSystems.CornDownloader.Activate";

        [STAThread]
        static int Main(string[] args)
        {
            appPaths.migrateLegacyData();
            appPaths.ensureDataDir();

            var opts = cliOptions.parse(args);
            if (args.Length > 0) cliRunner.attachParentConsole();   // print to the launching cmd/PowerShell if there is one
            if (opts.showHelp)    { cliRunner.output(cliOptions.helpText); showInfo(cliOptions.helpText); return 0; }
            if (opts.showVersion) { cliRunner.output(appInfo.version); showInfo($"{appInfo.name} {appInfo.version}"); return 0; }
            if (opts.error != null)
            {
                cliRunner.output("error: " + opts.error);
                // Dialog only for a GUI launch with nowhere else to report it (e.g. a bad shortcut).
                if (!opts.silent && !cliRunner.consoleAttached) MessageBox.Show(opts.error + "\n\n" + cliOptions.helpText, appInfo.name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return cliRunner.exitBadArgs;
            }

            // --check-update on its own only talks to GitHub, so it neither needs the
            // single-instance lock nor should it open the window.
            if (opts.checkUpdate && !opts.silent)
                return cliRunner.run(opts);

            // Single instance — two copies would race on settings.json and, worse, on winget.
            // Opening a mutex held by an elevated copy or another Windows user throws instead of
            // returning isFirst = false; either way another copy is running.
            Mutex mutex = null;
            bool isFirst = false, accessDenied = false;
            try { mutex = new Mutex(initiallyOwned: true, mutexName, out isFirst); }
            catch (UnauthorizedAccessException ex) { accessDenied = true; sessionLog.write("SINGLE-INSTANCE", ex); }
            using var mutexLifetime = mutex;
            if (!isFirst)
            {
                if (opts.silent)
                {
                    cliRunner.output($"{appInfo.name} is already running — refusing to start a second instance.");
                    return cliRunner.exitAlreadyRunning;
                }
                if (accessDenied)
                {
                    // Its window can't be activated from here, so say why nothing opened.
                    MessageBox.Show($"{appInfo.name} is already running as administrator or under another Windows user.\n\nClose that copy first.",
                        appInfo.name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return cliRunner.exitAlreadyRunning;
                }
                try { using var ev = EventWaitHandle.OpenExisting(activateEventName); ev.Set(); }
                catch (Exception ex) { sessionLog.write("ACTIVATE", ex); }   // other instance is mid-startup
                return 0;
            }

            if (opts.silent)
                return cliRunner.run(opts);

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Catch async-void handler exceptions instead of letting Windows' crash dialog
            // take the app down with no trail.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => handleUnhandled(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => handleUnhandled(e.ExceptionObject as Exception);

            sessionLog.sessionHeader("gui");

            var form = new mainForm(opts);
            using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, activateEventName);
            var watcher = new Thread(() =>
            {
                while (activate.WaitOne())
                {
                    try { form.BeginInvoke((Action)form.bringToFrontFromOtherInstance); }
                    catch (Exception ex) { sessionLog.write("ACTIVATE", ex); }
                }
            }) { IsBackground = true, Name = "SingleInstanceWatcher" };
            watcher.Start();

            Application.Run(form);
            return 0;
        }

        private static void showInfo(string text)
        {
            // Only pop a box when there's no console to print to.
            if (Environment.UserInteractive && !cliRunner.consoleAttached)
                MessageBox.Show(text, appInfo.name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void handleUnhandled(Exception ex)
        {
            if (ex == null) return;

            try
            {
                appPaths.ensureDataDir();
                File.AppendAllText(appPaths.crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            }
            catch { /* best-effort — never throw from the crash handler */ }
            sessionLog.write("CRASH", ex);

            try
            {
                MessageBox.Show(
                    $"{appInfo.name} hit an unexpected error:\n\n{ex.Message}\n\n" +
                    $"Details were saved to:\n{appPaths.crashLog}\n\n" +
                    "You can usually keep working — if something looks wrong, restart the app.",
                    "Unexpected error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch { /* crash handler: nothing left to fall back to */ }
        }
    }
}
