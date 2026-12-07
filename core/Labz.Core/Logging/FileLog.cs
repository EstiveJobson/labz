using System.Globalization;
using System.Text;

namespace Labz.Core.Logging;

/// <summary>Where the app writes what happened. It takes event codes and exceptions, never content.</summary>
public interface ILog
{
    /// <summary>Records that something happened, such as <c>project.saved</c>.</summary>
    void Event(string code);

    /// <summary>Records a failure: the code, the exception type and its stack trace, never its message.</summary>
    void Error(string code, Exception exception);
}

/// <summary>
/// The local log file (PKG-2): one file a day, <c>labz-yyyyMMdd.log</c>, and only the newest
/// <see cref="KeptFiles"/> are kept. A line holds a time, an event code and, for a failure, the
/// exception types and stack traces. Exception messages are left out, because they can carry file
/// names, typed values or project text, and the user profile folder is written as
/// <c>%USERPROFILE%</c>. Nothing here throws: a log that cannot be written is skipped.
/// </summary>
public sealed class FileLog : ILog
{
    public const int KeptFiles = 7;
    public const long MaxFileBytes = 1024 * 1024;
    public const string FilePrefix = "labz-";
    public const string FileExtension = ".log";
    public const string ProfileToken = "%USERPROFILE%";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _gate = new();
    private readonly TimeProvider _time;
    private readonly string? _profile;
    private string? _prunedFor;

    /// <param name="directory">The log folder, normally <c>%LOCALAPPDATA%\LABZ\logs</c>.</param>
    /// <param name="profilePath">The user profile folder to hide; the current user's when left out.</param>
    public FileLog(string directory, TimeProvider? time = null, string? profilePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = directory;
        _time = time ?? TimeProvider.System;
        var profile = profilePath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _profile = string.IsNullOrWhiteSpace(profile) ? null : profile.TrimEnd('\\', '/');
    }

    public string Directory { get; }

    /// <summary>The file that today's lines go to.</summary>
    public string CurrentPath => PathFor(_time.GetLocalNow());

    public void Event(string code) => Write(code, "INFO", null);

    public void Error(string code, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Write(code, "ERROR", Describe(exception));
    }

    /// <summary>Replaces the profile folder, in any letter case and with either slash, by <see cref="ProfileToken"/>.</summary>
    public static string Scrub(string text, string? profilePath)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.IsNullOrWhiteSpace(profilePath))
        {
            return text;
        }

        var profile = profilePath.TrimEnd('\\', '/');
        text = text.Replace(profile, ProfileToken, StringComparison.OrdinalIgnoreCase);
        return text.Replace(profile.Replace('\\', '/'), ProfileToken, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The exception types and stack traces, inner ones included, with no messages.</summary>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var text = new StringBuilder();
        var depth = 0;
        for (var current = exception; current is not null && depth < 8; current = current.InnerException, depth++)
        {
            if (depth > 0)
            {
                text.AppendLine().Append("  --- inner ");
            }

            text.Append(current.GetType().FullName);
            if (current.StackTrace is { } stack)
            {
                text.AppendLine().Append(stack);
            }

            if (current is AggregateException aggregate && aggregate.InnerExceptions.Count > 1)
            {
                text.AppendLine().Append(CultureInfo.InvariantCulture, $"  ({aggregate.InnerExceptions.Count} inner exceptions, the first is shown)");
            }
        }

        return text.ToString();
    }

    private string PathFor(DateTimeOffset now) =>
        Path.Combine(Directory, FilePrefix + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + FileExtension);

    private void Write(string code, string level, string? detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var now = _time.GetLocalNow();
        var line = new StringBuilder()
            .Append(now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
            .Append(' ').Append(level)
            .Append(' ').Append(code);
        if (detail is not null)
        {
            line.AppendLine().Append(detail);
        }

        line.AppendLine();
        var text = Scrub(line.ToString(), _profile);

        lock (_gate)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                var path = PathFor(now);
                if (_prunedFor != path)
                {
                    Prune(path);
                    _prunedFor = path;
                }

                var file = new FileInfo(path);
                if (file.Exists && file.Length >= MaxFileBytes)
                {
                    return;
                }

                File.AppendAllText(path, text, Utf8);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // A log that cannot be written must not stop the app.
            }
        }
    }

    // Keeps the newest files, counting the one about to be written.
    private void Prune(string current)
    {
        var old = System.IO.Directory.EnumerateFiles(Directory, FilePrefix + "*" + FileExtension)
            .Where(path => !string.Equals(path, current, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
            .Skip(KeptFiles - 1);
        foreach (var path in old)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Try again on another day.
            }
        }
    }
}

/// <summary>A log that drops everything, for tests and tools that keep no file.</summary>
public sealed class NullLog : ILog
{
    public static NullLog Instance { get; } = new();

    public void Event(string code)
    {
    }

    public void Error(string code, Exception exception)
    {
    }
}
