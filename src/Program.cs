using System;
using System.Threading;
using System.Windows;
using RelativePlus.Configuration;
using RelativePlus.Telemetry;
using RelativePlus.Ui;

namespace RelativePlus
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, "RelativePlus.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("RelativePlus is already running.", "RelativePlus",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return 1;
                }

                var cfg = new OverlayConfig(OverlayConfig.DefaultPath());
                cfg.Load();

                var telemetry = new TelemetryService
                {
                    RowsEachSide = cfg.RowsEachSide,
                    TyreLifeScale = cfg.TyreLifeScale,
                    FasterClassWindow = (float)cfg.FasterClassWindow
                };

                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var win = new OverlayWindow(cfg, telemetry);
                app.MainWindow = win;

                telemetry.Start();
                win.Show();

                // Hidden until we enter pit road; it shows itself.
                var svc = telemetry.PitMap.Service;
                svc.ManualServiceTime = cfg.PitServiceTime;
                svc.DefaultFuelRate = cfg.PitFuelRate;
                svc.DefaultTyreTime = cfg.PitTyreTime;
                telemetry.PitMap.DefaultLaneLoss = (float)cfg.PitLaneLossDefault;
                var pitMap = new PitMapWindow(cfg, telemetry);

                int rc = app.Run();

                telemetry.Dispose();
                return rc;
            }
        }
    }
}
