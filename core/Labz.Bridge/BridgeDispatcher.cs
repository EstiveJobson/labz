using Labz.Core;

namespace Labz.Bridge;

/// <summary>
/// Turns one inbound message into the outbound messages that answer it. It never throws:
/// a refused message becomes an <c>error</c> event and the session stays as it was.
/// </summary>
public sealed class BridgeDispatcher
{
    private readonly Lock _gate = new();
    private readonly Func<BridgeCommand, BridgeSession, string, IReadOnlyList<string>>? _faultInjection;
    private long _nextId;

    public BridgeDispatcher(BridgeSession? session = null)
        : this(session, null)
    {
    }

    // Tests use the fault hook to prove an unexpected exception never escapes.
    internal BridgeDispatcher(
        BridgeSession? session,
        Func<BridgeCommand, BridgeSession, string, IReadOnlyList<string>>? faultInjection)
    {
        Session = session ?? new BridgeSession();
        _faultInjection = faultInjection;
    }

    public BridgeSession Session { get; }

    /// <summary>Handles one message from the web UI. Safe to call from any thread.</summary>
    public IReadOnlyList<string> Handle(string? text)
    {
        lock (_gate)
        {
            string? replyTo = null;
            try
            {
                if (!BridgeReader.TryRead(text, out var command, out var rejection))
                {
                    return [Error(rejection!.ReplyTo, rejection.Code, rejection.Message)];
                }

                replyTo = command!.Id;
                if (_faultInjection is not null)
                {
                    return _faultInjection(command, Session, NextId());
                }

                return command.Type switch
                {
                    MessageTypes.Ping => [BridgeJson.Write(
                        MessageTypes.Pong,
                        NextId(),
                        command.Id,
                        new PongPayload(CoreInfo.Version, BridgeContract.Version))],
                    _ => [Error(command.Id, ErrorCodes.InvalidAction, Strings.ActionFailed)],
                };
            }
            catch (Exception)
            {
                return [Error(replyTo, ErrorCodes.InvalidAction, Strings.ActionFailed)];
            }
        }
    }

    private string Error(string? replyTo, string code, string message) =>
        BridgeJson.Write(MessageTypes.Error, NextId(), replyTo, new ErrorPayload(code, message));

    private string NextId() => $"core-{++_nextId}";
}
