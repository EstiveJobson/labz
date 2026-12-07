namespace Labz.Bridge;

/// <summary>
/// Protects the xAI key at rest. The host implements it with Windows DPAPI for the current user, so the
/// core stays free of Windows-only APIs (CORE-7). Both methods may throw when the data cannot be read.
/// </summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] data);

    byte[] Unprotect(byte[] data);
}

/// <summary>
/// What the assistant needs from the host (R6). With no options the assistant is off and says so in pt-BR;
/// design, calculation and simulation work either way (AI-8). Tests pass a fake HTTP handler: CI never
/// reaches the live API.
/// </summary>
public sealed class AssistantOptions
{
    public const string KeyVariable = "XAI_API_KEY";

    /// <summary>Sends the requests to xAI. The host passes a real handler; tests pass a fake one.</summary>
    public required HttpMessageHandler Handler { get; init; }

    /// <summary>Where the protected key and the settings are kept, normally <c>%LOCALAPPDATA%\LABZ</c>.</summary>
    public required string DataRoot { get; init; }

    /// <summary>Protects the stored key. Null means a key cannot be stored, only read from <see cref="KeyVariable"/>.</summary>
    public ISecretProtector? Protector { get; init; }

    /// <summary>Reads an environment variable. Null reads none.</summary>
    public Func<string, string?>? ReadEnvironment { get; init; }

    /// <summary>The xAI endpoint. Null uses the Responses API.</summary>
    public Uri? Endpoint { get; init; }

    /// <summary>How long one call may take. Null uses 60 s.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>The clock for history entries. Null uses the system clock.</summary>
    public TimeProvider? Time { get; init; }
}
