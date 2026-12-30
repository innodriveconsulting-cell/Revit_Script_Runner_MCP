using System.Text.Json.Nodes;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Protocol;

namespace ScriptRunner.Core.Methods;

/// <summary><c>undo_last_commit</c>: undoes the runner's newest commits, one at a time, while each is still Revit's last change.</summary>
public sealed class UndoLastCommitMethod : IRpcMethod
{
    /// <summary>The most commits one call may undo.</summary>
    public const int MaxCount = 10;

    private static readonly TimeSpan QueueWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ConfirmationWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(3);
    private readonly IMainThreadDispatcher<IRevitHost> _dispatcher;

    /// <summary>Initializes a new instance of the <see cref="UndoLastCommitMethod"/> class.</summary>
    /// <param name="dispatcher">The main-thread dispatcher.</param>
    public UndoLastCommitMethod(IMainThreadDispatcher<IRevitHost> dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;
    }

    /// <inheritdoc/>
    public string Name => "undo_last_commit";

    /// <inheritdoc/>
    public async Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        int count = 1;
        if (parameters["count"] is JsonNode countNode)
        {
            if (countNode.GetValueKind() != System.Text.Json.JsonValueKind.Number || !countNode.AsValue().TryGetValue(out count) || count is < 1 or > MaxCount)
            {
                throw new RpcException(JsonRpcErrorCodes.InvalidParams, "'count' must be a whole number from 1 to " + MaxCount + ".");
            }
        }

        // One commit at a time, newest first; each must be confirmed before the next is posted.
        var undone = new JsonArray();
        UndoOutcome? last = null;
        for (int i = 0; i < count; i++)
        {
            last = await UndoOneAsync(cancellationToken).ConfigureAwait(false);
            if (!last.Undone)
            {
                break;
            }

            undone.Add(last.RunId);
        }

        string message = last!.Message;
        if (count > 1)
        {
            message = "Undid " + undone.Count + " of " + count + " requested commit(s). " + (last.Undone ? string.Empty : "Stopped: " + last.Message);
        }

        return new JsonObject
        {
            ["undone"] = undone.Count == count,
            ["undoneCount"] = undone.Count,
            ["undoneRunIds"] = undone,
            ["runId"] = last.RunId,
            ["message"] = message.Trim(),
        };
    }

    private async Task<UndoOutcome> UndoOneAsync(CancellationToken cancellationToken)
    {
        UndoTicket ticket;
        try
        {
            ticket = await _dispatcher.InvokeAsync(host => host.RequestUndo(), QueueWait, cancellationToken).ConfigureAwait(false);
        }
        catch (QueueWaitTimeoutException ex)
        {
            throw new RpcException(JsonRpcErrorCodes.RevitBusy, "Revit busy: " + ex.Message);
        }

        if (ticket.Refusal is not null || ticket.Confirmation is null)
        {
            return ticket.Refusal ?? new UndoOutcome(false, "The undo was not posted.", null);
        }

        return await WaitForConfirmationAsync(ticket.Confirmation, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Revit runs a posted command once its message loop is idle. Testing showed that an idle Revit
    /// may not get there without a wake-up, and that wake-ups sent every half second
    /// (each an ExternalEvent) kept it from running the command at all. So: wait quietly first,
    /// and only if still unconfirmed send one empty main-thread job, then wait quietly again.
    /// </summary>
    private async Task<UndoOutcome> WaitForConfirmationAsync(Task<UndoOutcome> confirmation, CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + ConfirmationWait;
        await Task.WhenAny(confirmation, Task.Delay(QuietPeriod, cancellationToken)).ConfigureAwait(false);
        while (!confirmation.IsCompleted && DateTime.UtcNow < deadline)
        {
            try
            {
                await _dispatcher.InvokeAsync(_ => true, TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
            }
            catch (QueueWaitTimeoutException)
            {
                // Revit is busy (perhaps running the undo); keep waiting for the confirmation.
            }

            await Task.WhenAny(confirmation, Task.Delay(QuietPeriod, cancellationToken)).ConfigureAwait(false);
        }

        return confirmation.IsCompleted
            ? await confirmation.ConfigureAwait(false)
            : new UndoOutcome(false, "Revit's Undo was requested but not confirmed within 30 s (a dialog or command may be open). "
                + "The request stays pending: if Revit runs it later, the runner records it. Check the model, or ask the user to "
                + "use Undo in Revit; do not request another undo until then.", null);
    }
}
