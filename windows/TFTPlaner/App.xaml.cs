using System.Windows;

namespace TFTPlaner;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--tausche", var ziel, var prozess, var danach] && int.TryParse(prozess, out int id))
        {
            Shutdown(Updater.Helfer(ziel, id, danach == "start"));
            return;
        }
        if (e.Args is ["--leser-pruefen", var leserOrdner])
        {
            Shutdown(FigurenNetz.Pruefe(leserOrdner));
            return;
        }
        if (AppSettings.Load().AutoUpdate && Updater.StarteGeladenen())
        {
            Shutdown();
            return;
        }
        new MainWindow().Show();
    }
}
