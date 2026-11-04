namespace SimpleDisk.Application.Services;

/// <summary>
/// Wraps an <see cref="IProgress{T}"/> or callback action and throttles notifications to ~10 per second (100 ms default).
/// </summary>
public sealed class ThrottledProgress<T> : IProgress<T>
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMilliseconds(100);

    private readonly Action<T> _callback;
    private readonly TimeSpan _minInterval;
    private readonly TimeProvider _timeProvider;
    private readonly object _syncLock = new();
    private long _lastReportTimestamp;
    private T? _latestPendingValue;
    private bool _hasPendingValue;

    public ThrottledProgress(
        Action<T> callback,
        TimeSpan? minInterval = null,
        TimeProvider? timeProvider = null)
    {
        _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        _minInterval = minInterval ?? DefaultInterval;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public ThrottledProgress(
        IProgress<T> innerProgress,
        TimeSpan? minInterval = null,
        TimeProvider? timeProvider = null)
        : this(
            innerProgress is null ? throw new ArgumentNullException(nameof(innerProgress)) : innerProgress.Report,
            minInterval,
            timeProvider)
    {
    }

    public void Report(T value)
    {
        var shouldInvoke = false;
        lock (_syncLock)
        {
            var now = _timeProvider.GetTimestamp();
            if (_lastReportTimestamp == 0 ||
                _timeProvider.GetElapsedTime(_lastReportTimestamp, now) >= _minInterval)
            {
                _lastReportTimestamp = now;
                _hasPendingValue = false;
                _latestPendingValue = default;
                shouldInvoke = true;
            }
            else
            {
                _latestPendingValue = value;
                _hasPendingValue = true;
            }
        }

        if (shouldInvoke)
        {
            _callback(value);
        }
    }

    /// <summary>
    /// Forces immediate delivery of the most recent pending value, if any.
    /// </summary>
    public void Flush()
    {
        T? pending;
        lock (_syncLock)
        {
            if (!_hasPendingValue)
            {
                return;
            }

            pending = _latestPendingValue;
            _hasPendingValue = false;
            _latestPendingValue = default;
            _lastReportTimestamp = _timeProvider.GetTimestamp();
        }

        if (pending is not null)
        {
            _callback(pending);
        }
    }
}

