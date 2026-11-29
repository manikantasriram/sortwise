using System.IO;
using System.IO.Pipes;
using System.Text;

namespace Sortwise.Core;

/// <summary>
/// Single-instance messaging. A second launch (e.g. from the Explorer right-click menu) hands its command line
/// to the running copy over a named pipe and exits.
/// </summary>
public static class Ipc
{
    public static string PipeName(string suffix) => "Sortwise.Args." + Environment.UserName + suffix;

    public static bool TrySend(string suffix, string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName(suffix), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(string.Join('\n', args.Length == 0 ? new[] { "--show" } : args));
            client.Write(bytes);
            return true;
        }
        catch { return false; }
    }

    public static void Listen(string suffix, Action<string[]> onMessage)
    {
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName(suffix), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                    server.WaitForConnection();
                    using var ms = new MemoryStream();
                    server.CopyTo(ms);
                    var text = Encoding.UTF8.GetString(ms.ToArray());
                    onMessage(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
                }
                catch (Exception ex) { AppPaths.LogError("ipc", ex); Thread.Sleep(500); }
            }
        }) { IsBackground = true, Name = "ipc" }.Start();
    }
}
