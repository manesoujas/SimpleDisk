using SimpleDisk.Application.Abstractions;
using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Services;

/// <summary>
/// Thread-safe in-memory implementation of <see cref="ICleanupBasket"/>.
/// </summary>
public sealed class InMemoryCleanupBasket : ICleanupBasket
{
    private readonly Dictionary<string, CleanupBasketItem> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _syncLock = new();

    public event EventHandler? BasketChanged;

    public int Count
    {
        get
        {
            lock (_syncLock)
            {
                return _items.Count;
            }
        }
    }

    public long TotalBytes
    {
        get
        {
            lock (_syncLock)
            {
                long sum = 0;
                foreach (var item in _items.Values)
                {
                    sum += item.SizeBytes;
                }

                return sum;
            }
        }
    }

    public IReadOnlyList<CleanupBasketItem> GetItems()
    {
        lock (_syncLock)
        {
            return _items.Values
                .OrderByDescending(x => x.SizeBytes)
                .ToList();
        }
    }

    public bool Contains(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return false;
        }

        lock (_syncLock)
        {
            return _items.ContainsKey(fullPath);
        }
    }

    public void AddOrUpdate(CleanupBasketItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        lock (_syncLock)
        {
            _items[item.FullPath] = item;
        }

        BasketChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool Remove(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return false;
        }

        bool removed;
        lock (_syncLock)
        {
            removed = _items.Remove(fullPath);
        }

        if (removed)
        {
            BasketChanged?.Invoke(this, EventArgs.Empty);
        }

        return removed;
    }

    public void Clear()
    {
        var hadItems = false;
        lock (_syncLock)
        {
            if (_items.Count > 0)
            {
                _items.Clear();
                hadItems = true;
            }
        }

        if (hadItems)
        {
            BasketChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

