using System.Globalization;
using System.Threading.Channels;

namespace CleanArchitecture.Blazor.Application.Common.PublishStrategies;

/// <summary>
/// High-performance publisher using Channel with backpressure control
/// </summary>
public class ChannelBasedNoWaitPublisher : INotificationPublisher
{
    private readonly ILogger<ChannelBasedNoWaitPublisher> _logger;
    private readonly Channel<(Func<CancellationToken, ValueTask> Callback, string NotificationType)> _channel;
    private readonly ChannelWriter<(Func<CancellationToken, ValueTask> Callback, string NotificationType)> _writer;
    private readonly Task _processingTask;
    private int _disposeState;

    public ChannelBasedNoWaitPublisher(ILogger<ChannelBasedNoWaitPublisher> logger, int capacity = 1000)
    {
        _logger = logger;
        
        var options = new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        };

        _channel = Channel.CreateBounded<(Func<CancellationToken, ValueTask>, string)>(options);
        _writer = _channel.Writer;

        // Start background processing task
        _processingTask = Task.Run(ProcessNotifications);
    }

    public async ValueTask Publish<TNotification>(NotificationHandlers<TNotification> handlers, TNotification notification,
        CancellationToken cancellationToken)
        where TNotification : INotification
    {
        var handlerList = handlers.ToList();
        
        if (!handlerList.Any())
            return;

        // The processing task keeps the culture it was started with, so pass on the one of the publishing user.
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;

        // Add all handlers to channel for async processing
        foreach (var handler in handlerList)
        {
            try
            {
                await _writer.WriteAsync(
                    (token => HandleInCulture(handler, notification, culture, uiCulture, token), notification.GetType().Name),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to queue handler for {NotificationType}", notification.GetType().Name);
            }
        }
    }

    /// <summary>Being async, it leaves the culture of the processing task itself unchanged.</summary>
    private static async ValueTask HandleInCulture<TNotification>(INotificationHandler<TNotification> handler,
        TNotification notification, CultureInfo culture, CultureInfo uiCulture, CancellationToken cancellationToken)
        where TNotification : INotification
    {
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = uiCulture;
        await handler.Handle(notification, cancellationToken).ConfigureAwait(false);
    }

    private async Task ProcessNotifications()
    {
        await foreach (var (callback, notificationType) in _channel.Reader.ReadAllAsync())
        {
            try
            {
                await callback(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Handler execution failed for {NotificationType}: {ErrorMessage}", 
                    notificationType, ex.Message);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
        {
            return;
        }

        _writer.TryComplete();

        try
        {
            await _processingTask.ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            // The reader observed a normal channel shutdown while draining.
        }
    }
}
