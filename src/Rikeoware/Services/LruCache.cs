using System;
using System.Collections.Generic;

namespace Rikeoware.Services;

/// <summary>
/// High-performance thread-safe LRU cache with O(1) lookup and eviction.
/// </summary>
public sealed class LruCache<TKey, TValue> where TKey : notnull
{
    private readonly int _capacity;
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _map;
    private readonly LinkedList<(TKey Key, TValue Value)> _list = new();
    private readonly object _gate = new();

    public LruCache(int capacity, IEqualityComparer<TKey>? comparer = null)
    {
        _capacity = Math.Max(1, capacity);
        _map = new Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>>(_capacity, comparer ?? EqualityComparer<TKey>.Default);
    }

    public int Count
    {
        get { lock (_gate) return _map.Count; }
    }

    public bool TryGetValue(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _list.Remove(node);
                _list.AddLast(node);
                value = node.Value.Value;
                return true;
            }
            value = default!;
            return false;
        }
    }

    public void Set(TKey key, TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                _list.Remove(existing);
                _list.AddLast(existing);
                existing.Value = (key, value);
                return;
            }

            if (_map.Count >= _capacity)
            {
                var oldest = _list.First!;
                _list.RemoveFirst();
                _map.Remove(oldest.Value.Key);
            }

            var node = new LinkedListNode<(TKey Key, TValue Value)>((key, value));
            _list.AddLast(node);
            _map[key] = node;
        }
    }

    public bool Remove(TKey key)
    {
        lock (_gate)
        {
            if (_map.Remove(key, out var node))
            {
                _list.Remove(node);
                return true;
            }
            return false;
        }
    }

    public bool ContainsKey(TKey key)
    {
        lock (_gate) return _map.ContainsKey(key);
    }
}
