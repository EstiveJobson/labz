namespace Labz.Assistant;

/// <summary>How a reply was read: a value, or the pt-BR reasons it was refused.</summary>
public sealed record ReadOutcome<T>(T? Value, IReadOnlyList<string> Reasons)
    where T : class;

/// <summary>
/// The end of one request: a value read from Grok's reply, or the reasons of the last refusal, or the
/// failure that stopped the call. <see cref="Calls"/> counts the calls made (1, or 2 after the retry).
/// </summary>
public sealed record LoopResult<T>(T? Value, IReadOnlyList<string> Reasons, AssistantFailure? Failure, int Calls)
    where T : class;

/// <summary>
/// Asks Grok and reads the reply, with one automatic retry (D6, old SPEC §7.4): when the reader refuses
/// the first reply, the reasons go back to Grok once, and the second reply is final. A network or
/// credit failure is not retried; it is reported as it is (AI-8).
/// </summary>
public static class ProposalLoop
{
    public const int MaxCalls = 2;

    public static async Task<LoopResult<T>> RunAsync<T>(
        XaiClient client,
        string? apiKey,
        AssistantRequest request,
        Func<string, ReadOutcome<T>> read,
        CancellationToken cancellation)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(read);

        var messages = request.Messages.ToList();
        IReadOnlyList<string> reasons = [];
        for (var call = 1; call <= MaxCalls; call++)
        {
            var result = await client.CompleteAsync(apiKey, request with { Messages = messages }, cancellation).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                return new LoopResult<T>(null, reasons, result.Failure, call);
            }

            var outcome = read(result.Text!);
            if (outcome.Value is not null)
            {
                return new LoopResult<T>(outcome.Value, [], null, call);
            }

            reasons = outcome.Reasons;
            messages.Add(new AssistantMessage("assistant", result.Text!));
            messages.Add(new AssistantMessage("user", AssistantPrompts.Refused(reasons)));
        }

        return new LoopResult<T>(null, reasons, null, MaxCalls);
    }
}
