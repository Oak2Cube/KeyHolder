using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Security;
using KeyHolder.Domain.Tags;
using KeyHolder.Infrastructure.FakeData;

namespace KeyHolder.Infrastructure.InMemory;

/// <summary>
/// Thread-safe in-memory repository. It behaves like the SQLite repository and is used for contract tests
/// and design-time previews.
/// </summary>
public sealed class InMemoryEntryRepository : IEntryRepository, IVaultStateStore, IFakeDataStore, ITagColorStore
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, VaultEntry> _entries = [];
    private readonly Dictionary<(TagKind Kind, string Key), TagColorAssignment> _tagColors = [];
    private readonly IVaultSession? _session;
    private bool _dirty;
    private bool _seeded;

    public InMemoryEntryRepository()
    {
    }

    /// <summary>
    /// Creates a repository that, like the encrypted one, throws <see cref="VaultLockedException"/>
    /// while the given session is locked.
    /// </summary>
    public InMemoryEntryRepository(IVaultSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public Task<IReadOnlyList<EntrySummary>> ListSummariesAsync(CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<EntrySummary>>(
                _entries.Values.Select(entry => entry.ToSummary()).ToList());
        }
    }

    public Task<EntrySummary?> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        lock (_gate)
        {
            return Task.FromResult(_entries.TryGetValue(id, out var entry) ? entry.ToSummary() : null);
        }
    }

    public Task<EntrySecret?> GetSecretAsync(Guid id, CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        lock (_gate)
        {
            return Task.FromResult(_entries.TryGetValue(id, out var entry) ? entry.Secret : null);
        }
    }

    public Task<VaultEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        lock (_gate)
        {
            return Task.FromResult(_entries.GetValueOrDefault(id));
        }
    }

    public Task<IReadOnlyList<TagColorAssignment>> ListTagColorsAsync(CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<TagColorAssignment>>([.. _tagColors.Values]);
        }
    }

    public Task AddAsync(
        VaultEntry entry,
        IReadOnlyCollection<TagColorAssignment>? tagColors = null,
        CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        ArgumentNullException.ThrowIfNull(entry);

        var valid = entry with
        {
            Metadata = EntryValidator.EnsureValid(entry.Metadata),
            Secret = EntryValidator.EnsureValid(entry.Secret),
        };
        var colors = TagColorAssignments.Normalize(tagColors);

        lock (_gate)
        {
            if (!_entries.TryAdd(valid.Id, valid))
            {
                throw new InvalidOperationException("An entry with this id already exists.");
            }

            SaveTagColors(colors);
            PruneUnusedTagColors();
            _dirty = true;
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(
        Guid id,
        EntryMetadata metadata,
        EntrySecret? newSecret,
        DateTimeOffset now,
        IReadOnlyCollection<TagColorAssignment>? tagColors = null,
        CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        ArgumentNullException.ThrowIfNull(metadata);

        var normalizedMetadata = EntryValidator.EnsureValid(metadata);
        var normalizedSecret = newSecret is null ? null : EntryValidator.EnsureValid(newSecret);
        var colors = TagColorAssignments.Normalize(tagColors);

        lock (_gate)
        {
            if (!_entries.TryGetValue(id, out var existing))
            {
                return Task.FromResult(false);
            }

            _entries[id] = existing with
            {
                Metadata = normalizedMetadata,
                Secret = normalizedSecret ?? existing.Secret,
                UpdatedAt = now,
            };
            SaveTagColors(colors);
            PruneUnusedTagColors();
            _dirty = true;
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        lock (_gate)
        {
            var removed = _entries.Remove(id);
            if (removed)
            {
                PruneUnusedTagColors();
                _dirty = true;
            }

            return Task.FromResult(removed);
        }
    }

    public Task<bool> GetLocalChangedSinceReplicaAsync(CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        lock (_gate)
        {
            return Task.FromResult(_dirty);
        }
    }

    public Task<bool> SeedOnceAsync(
        IReadOnlyList<VaultEntry> entries,
        IReadOnlyCollection<TagColorAssignment>? tagColors = null,
        CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        ArgumentNullException.ThrowIfNull(entries);

        var colors = TagColorAssignments.Normalize(tagColors);

        lock (_gate)
        {
            if (_seeded)
            {
                return Task.FromResult(false);
            }

            foreach (var entry in entries)
            {
                _entries[entry.Id] = entry with
                {
                    Metadata = EntryValidator.EnsureValid(entry.Metadata),
                    Secret = EntryValidator.EnsureValid(entry.Secret),
                };
            }

            SaveTagColors(colors);
            PruneUnusedTagColors();
            _seeded = true;
            return Task.FromResult(true);
        }
    }

    private void EnsureUnlocked()
    {
        if (_session is { IsUnlocked: false })
        {
            throw new VaultLockedException();
        }
    }

    // Must be called inside the lock.
    private void SaveTagColors(IReadOnlyList<TagColorAssignment> colors)
    {
        foreach (var assignment in colors)
        {
            var key = (assignment.Kind, TagColors.KeyOf(assignment.Name));
            if (assignment.Color == TagColor.Default)
            {
                _tagColors.Remove(key);
            }
            else
            {
                _tagColors[key] = assignment;
            }
        }
    }

    // Must be called inside the lock. Drops colors for tags no entry uses any more.
    private void PruneUnusedTagColors()
    {
        var used = new HashSet<(TagKind Kind, string Key)>();
        foreach (var entry in _entries.Values)
        {
            foreach (var name in entry.Metadata.DTags)
            {
                used.Add((TagKind.Data, TagColors.KeyOf(name)));
            }

            foreach (var name in entry.Metadata.STags)
            {
                used.Add((TagKind.Security, TagColors.KeyOf(name)));
            }
        }

        foreach (var key in _tagColors.Keys.Where(key => !used.Contains(key)).ToList())
        {
            _tagColors.Remove(key);
        }
    }
}
