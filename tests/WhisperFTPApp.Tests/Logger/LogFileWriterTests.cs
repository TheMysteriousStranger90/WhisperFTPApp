using Microsoft.Extensions.Logging;
using WhisperFTPApp.Logger;

namespace WhisperFTPApp.Tests.Logger;

public sealed class LogFileWriterTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 9, 10, 30, 0, TimeSpan.Zero));

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Flush_WritesQueuedLinesWithTimestampAndLevel()
    {
        // Arrange
        using var writer = new LogFileWriter(_directory.Path, _clock);
        writer.Write(LogLevel.Warning, "disk almost full");

        // Act
        writer.Flush();

        // Assert
        var line = Assert.Single(File.ReadAllLines(Path.Combine(_directory.Path, "aziowhisperFTP_20261209.log")));
        Assert.Equal("2026-12-09 10:30:00.000 +00:00 [Warning    ] disk almost full", line);
    }

    [Fact]
    public void Flush_AfterMidnight_StartsTheNextDaysFile()
    {
        // Arrange: the old logger chose its file once at startup and kept writing into it the next day
        using var writer = new LogFileWriter(_directory.Path, _clock);
        _clock.Now = new DateTimeOffset(2026, 12, 9, 23, 59, 59, TimeSpan.Zero);
        writer.Write(LogLevel.Information, "before midnight");
        _clock.Now = _clock.Now.AddSeconds(2);
        writer.Write(LogLevel.Information, "after midnight");

        // Act: both lines are written in one batch, after midnight
        writer.Flush();

        // Assert: each line went to the file of the day it was logged on
        Assert.EndsWith("before midnight",
            Assert.Single(File.ReadAllLines(Path.Combine(_directory.Path, "aziowhisperFTP_20261209.log"))),
            StringComparison.Ordinal);
        Assert.EndsWith("after midnight",
            Assert.Single(File.ReadAllLines(Path.Combine(_directory.Path, "aziowhisperFTP_20261210.log"))),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Flush_WhenTheDayFileIsFull_ContinuesInANumberedFile()
    {
        // Arrange: room for about two lines per file
        using var writer = new LogFileWriter(_directory.Path, _clock, maxFileBytes: 120);
        for (var i = 1; i <= 5; i++)
        {
            writer.Write(LogLevel.Information, $"line {i}");
        }

        // Act
        writer.Flush();

        // Assert
        var files = Directory.GetFiles(_directory.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["aziowhisperFTP_20261209.log", "aziowhisperFTP_20261209_1.log", "aziowhisperFTP_20261209_2.log"],
            files);
        Assert.All(Directory.GetFiles(_directory.Path), path => Assert.True(new FileInfo(path).Length <= 120));
        Assert.Equal(5, Directory.GetFiles(_directory.Path).Sum(path => File.ReadAllLines(path).Length));
    }

    [Fact]
    public void Flush_KeepsOnlyTheNewestFiles()
    {
        // Arrange: logs of 5 earlier days
        for (var day = 1; day <= 5; day++)
        {
            var path = Path.Combine(_directory.Path, $"aziowhisperFTP_202612{day:00}.log");
            File.WriteAllText(path, "old");
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, day, 12, 0, 0, DateTimeKind.Utc));
        }

        var unrelated = Path.Combine(_directory.Path, "notes.txt");
        File.WriteAllText(unrelated, "keep me");
        using var writer = new LogFileWriter(_directory.Path, _clock, maxFiles: 3);
        writer.Write(LogLevel.Information, "today");

        // Act
        writer.Flush();

        // Assert: today's file and the two newest old ones; other files are never touched
        var logs = Directory.GetFiles(_directory.Path, "aziowhisperFTP_*.log").Select(Path.GetFileName)
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["aziowhisperFTP_20261204.log", "aziowhisperFTP_20261205.log", "aziowhisperFTP_20261209.log"],
            logs);
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public void Write_AfterDispose_IsIgnored()
    {
        // Arrange: ProcessExit flushes the static logger after the tests disposed its writer
        var writer = new LogFileWriter(_directory.Path, _clock);
        writer.Dispose();

        // Act
        var error = Record.Exception(() =>
        {
            writer.Write(LogLevel.Error, "late");
            writer.Flush();
        });

        // Assert
        Assert.Null(error);
        Assert.Empty(Directory.GetFiles(_directory.Path));
    }
}
