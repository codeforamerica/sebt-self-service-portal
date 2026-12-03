using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Hybrid;

namespace SEBT.Portal.Tests.Unit.Infrastructure.StateBackends;

/// <summary>
/// In-memory <see cref="HybridCache"/> that records entry options and tags for test assertions.
/// Entries never expire.
/// </summary>
internal sealed class RecordingHybridCache : HybridCache
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new();

    public List<string> RemovedTags { get; } = new();

    public IReadOnlyCollection<string> Keys => _entries.Keys.ToArray();

    public HybridCacheEntryOptions? OptionsFor(string key) =>
        _entries.TryGetValue(key, out Entry? entry) ? entry.Options : null;

    public IReadOnlyList<string> TagsFor(string key) =>
        _entries.TryGetValue(key, out Entry? entry) ? entry.Tags : [];

    public override async ValueTask<T> GetOrCreateAsync<TState, T>(
        string key,
        TState state,
        Func<TState, CancellationToken, ValueTask<T>> factory,
        HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default)
    {
        if (_entries.TryGetValue(key, out Entry? existing) && existing.Value is T cached)
        {
            return cached;
        }

        T produced = await factory(state, cancellationToken).ConfigureAwait(false);
        _entries[key] = new Entry(produced, options, tags?.ToList() ?? []);
        return produced;
    }

    public override ValueTask SetAsync<T>(
        string key,
        T value,
        HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default)
    {
        _entries[key] = new Entry(value, options, tags?.ToList() ?? []);
        return ValueTask.CompletedTask;
    }

    public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _entries.TryRemove(key, out _);
        return ValueTask.CompletedTask;
    }

    public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        RemovedTags.Add(tag);
        foreach (KeyValuePair<string, Entry> pair in _entries.Where(p => p.Value.Tags.Contains(tag)))
        {
            _entries.TryRemove(pair.Key, out _);
        }

        return ValueTask.CompletedTask;
    }

    private sealed record Entry(object? Value, HybridCacheEntryOptions? Options, List<string> Tags);
}
