using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Forma.App.Services;

/// <summary>Payload JSON yang dikirim dari instance sekunder ke instance utama.</summary>
public sealed record IpcPayload(string? PresetId, string[] FilePaths);

/// <summary>Koordinator single-instance menggunakan Mutex dan Named Pipe.</summary>
public sealed class SingleInstanceIpc : IDisposable
{
    private const string MutexName = @"Local\Forma_SingleInstance_Mutex";
    private const string PipeName = "Forma_SingleInstance_Pipe";
    private const int ClientRetryCount = 15;
    private const int ClientRetryDelayMs = 100;
    private const int ClientConnectTimeoutMs = 300;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly Mutex _mutex;
    private readonly bool _ownsMutex;
    private CancellationTokenSource? _listenerCts;
    private Task? _listenerTask;
    private bool _disposed;

    private SingleInstanceIpc(Mutex mutex, bool ownsMutex)
    {
        _mutex = mutex;
        _ownsMutex = ownsMutex;
    }

    /// <summary>Mencoba mengambil kunci instance utama. Mengembalikan null jika instance lain sudah berjalan.</summary>
    public static SingleInstanceIpc? TryAcquirePrimary()
    {
        var mutex = new Mutex(initiallyOwned: false, MutexName);
        var acquired = false;

        try
        {
            acquired = mutex.WaitOne(0, exitContext: false);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }
        catch
        {
            mutex.Dispose();
            return null;
        }

        if (acquired)
        {
            return new SingleInstanceIpc(mutex, ownsMutex: true);
        }

        mutex.Dispose();
        return null;
    }

    /// <summary>Mengirim payload ke instance utama dengan retry loop aman untuk peluncuran serentak.</summary>
    public static async Task<bool> SendToPrimaryAsync(IpcPayload payload, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);

        for (var attempt = 0; attempt < ClientRetryCount; attempt++)
        {
            try
            {
                await using var client = new NamedPipeClientStream(
                    ".",
                    PipeName,
                    PipeDirection.Out,
                    PipeOptions.Asynchronous);

                await client.ConnectAsync(ClientConnectTimeoutMs, ct).ConfigureAwait(false);

                await using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: false);
                await writer.WriteAsync(json).ConfigureAwait(false);
                await writer.FlushAsync(ct).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception) when (attempt < ClientRetryCount - 1)
            {
                try
                {
                    await Task.Delay(ClientRetryDelayMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Memulai listener pipe di background untuk menerima payload dari instance sekunder.</summary>
    public void StartListening(Func<IpcPayload, Task> onPayloadReceived)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(onPayloadReceived);

        if (_listenerTask is not null)
        {
            return;
        }

        _listenerCts = new CancellationTokenSource();
        var token = _listenerCts.Token;
        _listenerTask = Task.Run(() => ListenLoopAsync(onPayloadReceived, token), token);
    }

    private static async Task ListenLoopAsync(Func<IpcPayload, Task> onPayloadReceived, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                var raw = await reader.ReadToEndAsync(ct).ConfigureAwait(false);

                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                var payload = JsonSerializer.Deserialize<IpcPayload>(raw, JsonOptions);
                if (payload is not null)
                {
                    await onPayloadReceived(payload).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _listenerCts?.Cancel();
            _listenerCts?.Dispose();
        }
        catch
        {
        }

        if (_ownsMutex)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
            }
        }

        _mutex.Dispose();
    }
}
