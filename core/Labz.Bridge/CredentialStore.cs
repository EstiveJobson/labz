using System.Text;
using Labz.Core.Logging;

namespace Labz.Bridge;

/// <summary>Where the key in use comes from. The web is told only this, never the key (BRG-6).</summary>
public enum KeySource
{
    None,
    Stored,
    Environment,
}

/// <summary>
/// The xAI key: typed once in Configurações and kept only as protected bytes in
/// <c>assistant.credential</c> (AI-1), or read from <c>XAI_API_KEY</c>. A stored key wins over the
/// variable. The key is never logged, never written in plain text and never sent to the web.
/// </summary>
public sealed class CredentialStore
{
    public const string FileName = "assistant.credential";

    private readonly ISecretProtector? _protector;
    private readonly Func<string, string?> _readEnvironment;
    private readonly ILog _log;

    public CredentialStore(string dataRoot, ISecretProtector? protector, Func<string, string?>? readEnvironment = null, ILog? log = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        FilePath = Path.Combine(dataRoot, FileName);
        _protector = protector;
        _readEnvironment = readEnvironment ?? (_ => null);
        _log = log ?? NullLog.Instance;
    }

    public string FilePath { get; }

    /// <summary>True when a key can be stored (the host gave a protector).</summary>
    public bool CanStore => _protector is not null;

    /// <summary>The key to use and where it came from; (null, None) when there is none.</summary>
    public (string? Key, KeySource Source) Resolve()
    {
        if (LoadStored() is { } stored)
        {
            return (stored, KeySource.Stored);
        }

        var variable = _readEnvironment(AssistantOptions.KeyVariable)?.Trim();
        return string.IsNullOrEmpty(variable) ? (null, KeySource.None) : (variable, KeySource.Environment);
    }

    /// <summary>Protects and stores the key. Returns false when there is no protector or the write failed.</summary>
    public bool Save(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (_protector is null)
        {
            return false;
        }

        try
        {
            var data = _protector.Protect(Encoding.UTF8.GetBytes(key.Trim()));
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + ".tmp";
            File.WriteAllBytes(temporary, data);
            File.Move(temporary, FilePath, overwrite: true);
            _log.Event("assistant.credential.saved");
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _log.Event("assistant.credential.save_failed");
            return false;
        }
    }

    /// <summary>Removes the stored key. Returns false if the file could not be deleted.</summary>
    public bool Clear()
    {
        try
        {
            File.Delete(FilePath);
            _log.Event("assistant.credential.cleared");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Event("assistant.credential.clear_failed");
            return false;
        }
    }

    private string? LoadStored()
    {
        if (_protector is null || !File.Exists(FilePath))
        {
            return null;
        }

        try
        {
            var key = Encoding.UTF8.GetString(_protector.Unprotect(File.ReadAllBytes(FilePath))).Trim();
            return key.Length == 0 ? null : key;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Another Windows account, or a damaged file: treat it as no stored key.
            _log.Event("assistant.credential.unreadable");
            return null;
        }
    }
}
