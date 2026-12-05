using System.IO;
using System.IO.Pipes;
using System.Windows;
using Microsoft.Win32;

namespace Flotilla;

public static class Links
{
    const string Pipe = "Flotilla.ImportTest.Links";
    const string Scheme = "flotilla-importtest";
    public const string Handover = "--handover";

    static Mutex? single;

    public static string? Pending { get; set; }

    public static event Action<string>? Received;

    public static bool TakeOver(string[] args)
    {
        Pending = args.FirstOrDefault(a => a.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase));
        single = new Mutex(true, @"Local\Flotilla.ImportTest.Single", out var first);
        if (first || args.Contains(Handover)) return true;

        try
        {
            using var client = new NamedPipeClientStream(".", Pipe, PipeDirection.Out);
            client.Connect(2000);
            using var writer = new StreamWriter(client);
            writer.WriteLine(Pending ?? "show");
        }
        catch (Exception e) when (e is IOException or TimeoutException) { }
        return false;
    }

    public static void Listen() => _ = Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                await using var server = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync();
                using var reader = new StreamReader(server);
                if (await reader.ReadLineAsync() is { } message)
                    Application.Current?.Dispatcher.BeginInvoke(() => Received?.Invoke(message));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(1000);
            }
        }
    });

    public static void Register()
    {
        // Portable test edition does not register or replace any URI handler.
    }
}
