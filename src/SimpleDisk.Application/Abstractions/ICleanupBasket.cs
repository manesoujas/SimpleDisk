using SimpleDisk.Core.Models;

namespace SimpleDisk.Application.Abstractions;

/// <summary>
/// Manages the in-memory user-selected cleanup basket across Large Files, Duplicate Finder, and Cleanup Assistant.
/// </summary>
public interface ICleanupBasket
{
    event EventHandler? BasketChanged;

    int Count { get; }

    long TotalBytes { get; }

    IReadOnlyList<CleanupBasketItem> GetItems();

    bool Contains(string fullPath);

    void AddOrUpdate(CleanupBasketItem item);

    bool Remove(string fullPath);

    void Clear();
}

