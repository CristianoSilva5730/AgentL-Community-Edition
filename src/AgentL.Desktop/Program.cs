using System.Globalization;

namespace AgentL.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var cultura = new CultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = cultura;
        CultureInfo.DefaultThreadCurrentUICulture = cultura;

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
