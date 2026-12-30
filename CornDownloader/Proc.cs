using System;
using System.Diagnostics;

namespace CornDownloader
{
    internal static class proc
    {
        // Opens a URL, file or folder with its default handler.
        public static void open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { sessionLog.write("OPEN " + target, ex); }
        }
    }
}
