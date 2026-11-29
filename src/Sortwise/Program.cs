using Velopack;

namespace Sortwise;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Lets the Velopack installer/updater run its install, update and uninstall hooks.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                Core.StartupManager.Apply(false);
                Core.ShellIntegration.Apply(false);
            })
            .Run();

        // Short-lived elevated helper for Storage Cleaner's Windows clean-ups (accepts category ids only).
        if (args.Length == 3 && args[0] == "--elevated-clean")
        {
            Environment.ExitCode = Core.Tools.SystemCleanup.RunElevated(args[1], args[2]);
            return;
        }

        // One copy only. A second launch (Start menu, Explorer right-click…) passes its arguments to the running copy.
        // string.GetHashCode() differs per process, so use a stable hash for the test-copy suffix.
        var suffix = Core.AppPaths.HomeOverride is { } home
            ? "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(home.ToLowerInvariant())))[..12]
            : "";
        using var mutex = new Mutex(true, @"Local\Sortwise.SingleInstance" + suffix, out bool first);
        if (!first)
        {
            Core.Ipc.TrySend(suffix, args);
            return;
        }

        var app = new App();
        app.InitializeComponent();
        Core.Ipc.Listen(suffix, msg => app.Dispatcher.BeginInvoke(() => App.HandleArgs(msg)));
        app.Run();
    }
}
