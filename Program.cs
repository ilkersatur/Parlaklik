namespace Parlaklik;

internal static class Program
{
    private const string MutexName = "Parlaklik_TekKopya";
    private const string ShowEventName = "Parlaklik_PaneliGoster";

    /// <summary>Windows açılışında bu argümanla başlatılır: panel açılmaz, yalnızca tepsiye yerleşir.</summary>
    public const string AutostartArg = "--autostart";

    [STAThread]
    private static void Main(string[] args)
    {
        bool fromAutostart = args.Any(a => a.Equals(AutostartArg, StringComparison.OrdinalIgnoreCase));

        using var mutex = new Mutex(true, MutexName, out bool created);
        if (!created)
        {
            // Uygulama zaten çalışıyor (ör. masaüstü kısayoluna tıklandı): çalışan kopyanın panelini aç.
            if (!fromAutostart && EventWaitHandle.TryOpenExisting(ShowEventName, out var ev))
                using (ev) ev.Set();
            return;
        }

        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);

        ApplicationConfiguration.Initialize();
        var app = new TrayApp(showPanelOnStart: !fromAutostart);

        // İkinci kopyalardan gelen "paneli göster" isteklerini dinle.
        var listener = new Thread(() =>
        {
            while (showEvent.WaitOne())
            {
                if (app.IsExiting) return;
                app.ShowPanelFromAnyThread();
            }
        }) { IsBackground = true, Name = "PanelGosterDinleyici" };
        listener.Start();

        Application.Run(app);
    }
}
