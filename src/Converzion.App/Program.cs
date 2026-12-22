namespace Converzion.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if DEBUG || UI_SMOKE_TEST
        if (args.Length >= 2 &&
            string.Equals(args[0], "--ui-smoke-test", StringComparison.OrdinalIgnoreCase))
        {
            return Diagnostics.UiSmokeTest.Run(args[1], args.Length >= 3 ? args[2] : null);
        }
#endif

        var application = new App();
        application.InitializeComponent();
        return application.Run();
    }
}
