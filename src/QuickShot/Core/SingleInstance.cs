using System.IO;
using System.IO.Pipes;

namespace QuickShot.Core;

/// <summary>单实例：Mutex 抢占 + 命名管道把命令转发给常驻实例。</summary>
public sealed class SingleInstance : IDisposable
{
    private static string PipeName => "QuickShot.cmd." + Environment.UserName;
    private static string MutexName => "Local\\QuickShot." + Environment.UserName;
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();
    public bool IsFirst { get; }

    public SingleInstance()
    {
        _mutex = new Mutex(true, MutexName, out bool created);
        IsFirst = created;
    }

    public void StartServer(Action<string> onCommand)
    {
        Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(_cts.Token);
                    using var reader = new StreamReader(server);
                    var line = await reader.ReadLineAsync(_cts.Token);
                    if (!string.IsNullOrWhiteSpace(line)) onCommand(line.Trim());
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { Logger.Warn("pipe: " + ex.Message); }
            }
        });
    }

    public static bool SendCommand(string command)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(800);
            using var writer = new StreamWriter(client);
            writer.WriteLine(command);
            writer.Flush();
            return true;
        }
        catch { return false; }
    }

    public void Dispose()
    {
        _cts.Cancel();
        if (IsFirst) { try { _mutex.ReleaseMutex(); } catch { } }
        _mutex.Dispose();
        _cts.Dispose();
    }
}
