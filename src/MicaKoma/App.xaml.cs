global using System.IO;
global using MicaKoma.Localization;
using System.Windows;
namespace MicaKoma;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Strings.Initialize();
        base.OnStartup(e);
    }
}
