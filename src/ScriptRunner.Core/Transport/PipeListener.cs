using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using ScriptRunner.Core.Logging;
using ScriptRunner.Core.Protocol;
using ScriptRunner.Core.Security;

namespace ScriptRunner.Core.Transport;

/// <summary>
/// Accepts clients on a named pipe restricted to the current Windows user and answers one
/// JSON-RPC line per request.
/// THREADING RULE: everything here runs on background threads. Never touch the Revit API
/// (Document, Element, UIApplication, ...) from this class; hand work to the main-thread queue.
/// </summary>
public sealed class PipeListener : IAsyncDisposable
{
    private static readonly byte[] Newline = "\n"u8.ToArray();
    private readonly string _pipeName;
    private readonly RequestRouter _router;
    private readonly IRunnerLogger _logger;
    private readonly int _maxLineBytes;
    private readonly ConcurrentDictionary<NamedPipeServerStream, Task> _connections = new();
    private CancellationTokenSource? _stop;
    private Task? _acceptLoop;

    /// <summary>Initializes a new instance of the <see cref="PipeListener"/> class.</summary>
    /// <param name="pipeName">The pipe name without the <c>\\.\pipe\</c> prefix.</param>
    /// <param name="router">The request router.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="maxLineBytes">The request size limit.</param>
    public PipeListener(string pipeName, RequestRouter router, IRunnerLogger logger, int maxLineBytes = RunnerInfo.MaxRequestBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(logger);
        _pipeName = pipeName;
        _router = router;
        _logger = logger;
        _maxLineBytes = maxLineBytes;
    }

    /// <summary>Gets the full pipe path clients open.</summary>
    public string PipePath => @"\\.\pipe\" + _pipeName;

    /// <summary>Gets a value indicating whether the listener is accepting clients.</summary>
    public bool IsRunning => _acceptLoop is { IsCompleted: false };

    /// <summary>Starts accepting clients on a background task.</summary>
    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        // Create the first instance synchronously so a name clash fails here, not silently later.
        NamedPipeServerStream first = CreateServerInstance(firstInstance: true);
        _stop = new CancellationTokenSource();
        CancellationToken token = _stop.Token;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(first, token), CancellationToken.None);
        _logger.Log(RunnerLogLevel.Info, "Pipe listener started on " + PipePath + ".");
    }

    /// <summary>Stops accepting clients and closes open connections.</summary>
    /// <returns>A task that completes when everything is closed.</returns>
    public async Task StopAsync()
    {
        if (_stop is null)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        foreach (NamedPipeServerStream connection in _connections.Keys)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }

        if (_acceptLoop is not null)
        {
            await _acceptLoop.ConfigureAwait(false);
        }

        await Task.WhenAll(_connections.Values).ConfigureAwait(false);
        _stop.Dispose();
        _stop = null;
        _acceptLoop = null;
        _logger.Log(RunnerLogLevel.Info, "Pipe listener stopped.");
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private NamedPipeServerStream CreateServerInstance(bool firstInstance)
    {
        // The explicit ACL below restricts the pipe to the current user. .NET does not allow it to be
        // combined with PipeOptions.CurrentUserOnly, which would set an equivalent ACL implicitly.
        PipeOptions options = PipeOptions.Asynchronous;
        if (firstInstance)
        {
            // Fails if another process already owns this pipe name (prevents name squatting).
            options |= PipeOptions.FirstPipeInstance;
        }

        return NamedPipeServerStreamAcl.Create(
            _pipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            options,
            inBufferSize: 0,
            outBufferSize: 0,
            UserOnlyAcl.ForPipe());
    }

    private async Task AcceptLoopAsync(NamedPipeServerStream first, CancellationToken cancellationToken)
    {
        NamedPipeServerStream? next = first;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                next ??= CreateServerInstance(firstInstance: false);
                await next.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                NamedPipeServerStream connected = next;
                next = null;
                _connections[connected] = Task.Run(() => ServeAsync(connected, cancellationToken), CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal stop.
        }
        catch (IOException ex)
        {
            _logger.Log(RunnerLogLevel.Error, "Pipe listener stopped after an I/O error: " + ex.Message);
        }
        finally
        {
            if (next is not null)
            {
                await next.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream connection, CancellationToken cancellationToken)
    {
        try
        {
            var reader = new LineReader(connection, _maxLineBytes);
            while (!cancellationToken.IsCancellationRequested)
            {
                LineReadResult read = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (read.Status == LineReadStatus.EndOfStream)
                {
                    break;
                }

                if (read.Status == LineReadStatus.TooLong)
                {
                    _logger.Log(RunnerLogLevel.Warning, "Rejected a request larger than " + _maxLineBytes + " bytes; closing the connection.");
                    await WriteLineAsync(
                        connection,
                        JsonRpcMessages.Error(null, JsonRpcErrorCodes.InvalidRequest, "Request exceeds the " + (_maxLineBytes / (1024 * 1024)) + " MB limit."),
                        cancellationToken).ConfigureAwait(false);
                    break;
                }

                if (string.IsNullOrWhiteSpace(read.Line))
                {
                    continue;
                }

                string response = await _router.HandleAsync(read.Line, cancellationToken).ConfigureAwait(false);
                await WriteLineAsync(connection, response, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Listener stopping.
        }
        catch (IOException ex)
        {
            _logger.Log(RunnerLogLevel.Debug, "Client connection closed: " + ex.Message);
        }
        catch (ObjectDisposedException)
        {
            // Connection closed by StopAsync.
        }
        finally
        {
            _connections.TryRemove(connection, out _);
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static async Task WriteLineAsync(Stream stream, string line, CancellationToken cancellationToken)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(line);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(Newline, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
