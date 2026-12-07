using System.Text;
using Labz.Core.Logging;

namespace Labz.Core.Tests.Logging;

public sealed class FileLogTests : IDisposable
{
    private const string Profile = @"C:\Users\Pessoa Teste";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("labz-log-");
    private readonly Clock _clock = new(new DateTimeOffset(2026, 12, 6, 10, 30, 0, TimeSpan.Zero));

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void Writes_one_file_a_day_named_by_the_date()
    {
        var log = new FileLog(_folder.FullName, _clock, Profile);

        log.Event("app.started");
        _clock.Now = _clock.Now.AddDays(1);
        log.Event("project.saved");

        Assert.Equal(["labz-20261206.log", "labz-20261207.log"], LogNames());
        var first = File.ReadAllText(Path.Combine(_folder.FullName, "labz-20261206.log"));
        Assert.Matches(@"^2026-12-06T10:30:00\.000\+00:00 INFO app\.started\r?\n$", first);
    }

    [Fact]
    public void Keeps_only_the_newest_seven_files()
    {
        for (var day = 1; day <= 9; day++)
        {
            File.WriteAllText(Path.Combine(_folder.FullName, $"labz-202611{day:00}.log"), "old\n");
        }

        File.WriteAllText(Path.Combine(_folder.FullName, "notes.txt"), "kept\n");
        new FileLog(_folder.FullName, _clock, Profile).Event("app.started");

        Assert.Equal(
            ["labz-20261104.log", "labz-20261105.log", "labz-20261106.log", "labz-20261107.log", "labz-20261108.log", "labz-20261109.log", "labz-20261206.log"],
            LogNames());
        Assert.True(File.Exists(Path.Combine(_folder.FullName, "notes.txt")));
    }

    [Fact]
    public void An_error_keeps_the_types_and_stack_but_not_the_messages()
    {
        var log = new FileLog(_folder.FullName, _clock, Profile);
        var exception = Thrown(() => throw new InvalidOperationException(
            "outer message R1 = 220 Ω", new IOException(@"C:\Users\Pessoa Teste\Documents\meu projeto.labz.json")));

        log.Error("dispatcher.failed", exception);

        var text = File.ReadAllText(log.CurrentPath);
        Assert.Contains("ERROR dispatcher.failed", text, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException", text, StringComparison.Ordinal);
        Assert.Contains("--- inner System.IO.IOException", text, StringComparison.Ordinal);
        Assert.Contains(nameof(Thrown), text, StringComparison.Ordinal);
        Assert.DoesNotContain("outer message", text, StringComparison.Ordinal);
        Assert.DoesNotContain("220", text, StringComparison.Ordinal);
        Assert.DoesNotContain("meu projeto", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"   at X() in C:\Users\Pessoa Teste\Desktop\labz\X.cs:line 3", @"   at X() in %USERPROFILE%\Desktop\labz\X.cs:line 3")]
    [InlineData(@"in c:\users\pessoa teste\x.cs", @"in %USERPROFILE%\x.cs")]
    [InlineData("in C:/Users/Pessoa Teste/x.cs", "in %USERPROFILE%/x.cs")]
    [InlineData(@"in D:\a\labz\x.cs", @"in D:\a\labz\x.cs")]
    public void The_profile_folder_is_written_as_a_variable(string text, string expected)
    {
        Assert.Equal(expected, FileLog.Scrub(text, Profile + @"\"));
    }

    [Fact]
    public void Lines_are_scrubbed_before_they_are_written()
    {
        var log = new FileLog(_folder.FullName, _clock, Profile);

        log.Event(@"code.from C:\Users\Pessoa Teste\x");

        Assert.Contains(@"code.from %USERPROFILE%\x", File.ReadAllText(log.CurrentPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Stops_writing_when_the_day_file_is_full()
    {
        var log = new FileLog(_folder.FullName, _clock, Profile);
        File.WriteAllText(log.CurrentPath, new string('x', (int)FileLog.MaxFileBytes), new UTF8Encoding(false));

        log.Event("app.started");

        Assert.Equal(FileLog.MaxFileBytes, new FileInfo(log.CurrentPath).Length);
    }

    [Fact]
    public void A_log_that_cannot_be_written_does_not_throw()
    {
        // A file where the folder should be: every write fails.
        var blocked = Path.Combine(_folder.FullName, "blocked");
        File.WriteAllText(blocked, string.Empty);
        var log = new FileLog(blocked, _clock, Profile);

        log.Event("app.started");
        log.Error("dispatcher.failed", new InvalidOperationException());

        Assert.True(File.Exists(blocked));
    }

    [Fact]
    public void Concurrent_writers_keep_every_line()
    {
        var log = new FileLog(_folder.FullName, _clock, Profile);

        Parallel.For(0, 200, i => log.Event("event." + i));

        Assert.Equal(200, File.ReadAllLines(log.CurrentPath).Length);
    }

    private string[] LogNames() =>
        [.. _folder.EnumerateFiles("*.log").Select(file => file.Name).Order(StringComparer.Ordinal)];

    private static Exception Thrown(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
