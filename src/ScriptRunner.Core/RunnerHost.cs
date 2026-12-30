using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Logging;
using ScriptRunner.Core.Methods;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Protocol;
using ScriptRunner.Core.Runs;
using ScriptRunner.Core.Security;
using ScriptRunner.Core.Transport;

namespace ScriptRunner.Core;

/// <summary>
/// Composes one listener session: token, methods, router, pipe listener and session file.
/// Each <see cref="Start"/> creates a new token. Used by the Revit add-in and the dev host.
/// </summary>
public sealed class RunnerHost : IAsyncDisposable
{
    private readonly RunnerPaths _paths;
    private readonly int _processId;
    private readonly string _revitVersion;
    private readonly IMainThreadDispatcher<IRevitHost> _queue;
    private readonly IRunnerLogger _logger;
    private readonly SessionFileWriter _sessionFile;
    private readonly string _engineName;
    private readonly Lock _gate = new();
    private readonly DryRunStore _dryRuns = new();
    private readonly RunnerState _state;
    private PipeListener? _listener;
    private SessionInfo? _session;

    /// <summary>Initializes a new instance of the <see cref="RunnerHost"/> class.</summary>
    /// <param name="paths">The runner paths.</param>
    /// <param name="processId">The Revit process id.</param>
    /// <param name="revitVersion">The Revit version.</param>
    /// <param name="queue">The main-thread dispatcher.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="engineName">The script engine name.</param>
    /// <param name="state">Values the add-in publishes for <c>ping</c>; a private instance when omitted.</param>
    public RunnerHost(RunnerPaths paths, int processId, string revitVersion, IMainThreadDispatcher<IRevitHost> queue, IRunnerLogger logger, string engineName, RunnerState? state = null)
    {
        _state = state ?? new RunnerState();
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(revitVersion);
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(logger);
        _paths = paths;
        _processId = processId;
        _revitVersion = revitVersion;
        _queue = queue;
        _logger = logger;
        _sessionFile = new SessionFileWriter(paths);
        _engineName = engineName ?? throw new ArgumentNullException(nameof(engineName));
    }

    /// <summary>Gets a value indicating whether the listener is running.</summary>
    public bool IsRunning => _listener?.IsRunning == true;

    /// <summary>Gets the current session file path, or <see langword="null"/> when stopped.</summary>
    public string? SessionFilePath => _session is null ? null : _paths.SessionFile(_processId);

    /// <summary>Starts the listener and writes the session file.</summary>
    /// <param name="activeDocumentTitle">The active document title, if any.</param>
    public void Start(string? activeDocumentTitle)
    {
        lock (_gate)
        {
            if (IsRunning)
            {
                return;
            }

            var token = new TokenProvider();
            var config = new ConfigLoader(_paths.ConfigFile);
            var run = new RunScriptMethod(_queue, new RunLogWriter(_paths), _logger, _engineName, config, _dryRuns);
            IRpcMethod[] methods =
            [
                new PingMethod(_revitVersion, _engineName, _queue, config, _state),
                new ListDocumentsMethod(_queue),
                run,
                new CommitDryRunMethod(run, _dryRuns),
                new UndoLastCommitMethod(_queue),
            ];
            var router = new RequestRouter(token, methods, _logger);
            string pipeName = RunnerInfo.PipeName(_processId);
            _listener = new PipeListener(pipeName, router, _logger);
            _listener.Start();

            _session = new SessionInfo(
                _processId,
                _listener.PipePath,
                token.Token,
                _revitVersion,
                RunnerInfo.Version,
                RunnerInfo.ProtocolVersion,
                activeDocumentTitle,
                DateTimeOffset.UtcNow);
            _sessionFile.Write(_session);
            _logger.Log(RunnerLogLevel.Info, "Runner " + RunnerInfo.Version + " started; session file written for pid " + _processId + ".");
        }
    }

    /// <summary>Updates the active document title in the session file.</summary>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    public void UpdateActiveDocument(string? title)
    {
        lock (_gate)
        {
            if (_session is null || _session.DocumentTitle == title)
            {
                return;
            }

            _session = _session with { DocumentTitle = title };
            _sessionFile.Write(_session);
        }
    }

    /// <summary>Stops the listener and deletes the session file.</summary>
    /// <returns>A task that completes when stopped.</returns>
    public async Task StopAsync()
    {
        PipeListener? listener;
        lock (_gate)
        {
            listener = _listener;
            _listener = null;
            _session = null;
            _sessionFile.Delete(_processId);
        }

        if (listener is not null)
        {
            await listener.StopAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);
}
