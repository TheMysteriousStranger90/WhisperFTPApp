using WhisperFTPApp.Services;

namespace WhisperFTPApp.Tests.Services;

/// <summary>
/// A mutex belongs to the thread that acquired it and can be re-acquired by that thread, so the
/// "second instance" always runs on its own thread, like a second process would.
/// </summary>
public sealed class SingleInstanceServiceTests
{
    private readonly string _mutexName = $"Local\\WhisperFTPApp.Tests_{Guid.NewGuid():N}";

    [Fact]
    public void GetMutexName_UsesTheGlobalNamespaceAndTheUserSid()
    {
        // Act
        var name = SingleInstanceService.GetMutexName("S-1-5-21-1000");

        // Assert: one instance per user across sessions, different users never block each other
        Assert.StartsWith("Global\\", name, StringComparison.Ordinal);
        Assert.EndsWith("S-1-5-21-1000", name, StringComparison.Ordinal);
    }

    [Fact]
    public void GetMutexName_ForDifferentUsers_IsDifferent()
    {
        // Act
        var first = SingleInstanceService.GetMutexName("S-1-5-21-1000");
        var second = SingleInstanceService.GetMutexName("S-1-5-21-1001");

        // Assert
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void TryAcquire_WhenAnotherInstanceIsRunning_ReturnsFalse()
    {
        // Arrange
        using var running = new SingleInstanceService(_mutexName);
        Assert.True(running.TryAcquire());

        // Act
        var secondAcquired = AcquireOnOtherThread();

        // Assert
        Assert.False(secondAcquired);
    }

    [Fact]
    public void TryAcquire_AfterTheRunningInstanceExited_ReturnsTrue()
    {
        // Arrange
        var running = new SingleInstanceService(_mutexName);
        Assert.True(running.TryAcquire());
        running.Dispose();

        // Act
        var secondAcquired = AcquireOnOtherThread();

        // Assert
        Assert.True(secondAcquired);
    }

    [Fact]
    public void TryAcquire_WhenTheMutexCannotBeCreated_AllowsStarting()
    {
        // Arrange: a backslash after the namespace prefix makes the name invalid for the OS
        using var service = new SingleInstanceService($"{_mutexName}\\invalid");

        // Act
        var acquired = service.TryAcquire();

        // Assert
        Assert.True(acquired);
    }

    private bool AcquireOnOtherThread()
    {
        var acquired = false;
        var thread = new Thread(() =>
        {
            using var second = new SingleInstanceService(_mutexName);
            acquired = second.TryAcquire();
        });
        thread.Start();
        thread.Join();
        return acquired;
    }
}
