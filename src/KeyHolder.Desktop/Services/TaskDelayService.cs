namespace KeyHolder.Desktop.Services;

internal sealed class TaskDelayService : IDelayService
{
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default) =>
        Task.Delay(delay, cancellationToken);
}