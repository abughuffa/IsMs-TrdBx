#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Wialon;

public class WialonSessionBackgroundServiceTests
{
    /// <summary>
    /// When the app fails to start (for example its port is in use), the host disposes the service
    /// without stopping it, possibly while the first Wialon login is still running.
    /// </summary>
    [Test]
    public async Task DisposedDuringTheFirstLogin_EndsWithoutUsingADisposedObject()
    {
        var loginStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wialon = new Mock<IWialonService>();
        wialon.Setup(w => w.EnsureSessionAsync(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken ct) =>
            {
                loginStarted.TrySetResult();
                await Task.Delay(Timeout.Infinite, ct);
                return true;
            });
        var service = new WialonSessionBackgroundService(wialon.Object, NullLogger<WialonSessionBackgroundService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await loginStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        service.Dispose();

        var run = service.ExecuteTask!;
        await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5)));
        run.IsCompleted.Should().BeTrue();
        run.Exception?.GetBaseException().Should().BeNull();
        wialon.Verify(w => w.LogoutAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
