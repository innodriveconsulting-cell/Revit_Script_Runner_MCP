using System.Globalization;

namespace ScriptRunner.Core.Runs;

/// <summary>
/// Accumulates element changes per document across all transactions of a run and reduces them to
/// the net effect (an element added then deleted is not reported; a new element's later
/// modifications count only as added).
/// </summary>
public sealed class ChangeCollector
{
    /// <summary>Default number of elements listed per change kind in a result (config <c>maxListedChanges</c>).</summary>
    public const int DefaultMaxListed = 50;

    /// <summary>Category bucket used when the category of an element cannot be determined.</summary>
    public const string UnknownCategory = "(no category)";

    /// <summary>Category bucket for deleted elements whose category could not be learnt.</summary>
    public const string DeletedUnknownCategory = "(deleted, category unknown)";

    private readonly Dictionary<string, DocumentChanges> _documents = new(StringComparer.Ordinal);

    /// <summary>Gets the keys of documents that changed.</summary>
    public IEnumerable<string> ChangedDocuments => _documents.Where(d => d.Value.HasChanges).Select(d => d.Key);

    /// <summary>Records one change.</summary>
    /// <param name="documentKey">A stable key for the document (for example its path or title).</param>
    /// <param name="kind">The kind of change.</param>
    /// <param name="elementId">The element id.</param>
    /// <param name="category">The category name, if known.</param>
    /// <param name="role">How the element is counted, if known.</param>
    public void Record(string documentKey, ChangeKind kind, long elementId, string? category, ElementRole role = ElementRole.Unknown)
    {
        if (!_documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            changes = new DocumentChanges();
            _documents[documentKey] = changes;
        }

        if (category is not null)
        {
            changes.Categories[elementId] = category;
        }

        if (role != ElementRole.Unknown)
        {
            changes.Roles[elementId] = role;
        }

        switch (kind)
        {
            case ChangeKind.Added:
                changes.Deleted.Remove(elementId);
                changes.Added.Add(elementId);
                break;
            case ChangeKind.Modified:
                if (!changes.Added.Contains(elementId))
                {
                    changes.Modified.Add(elementId);
                }

                break;
            case ChangeKind.Deleted:
                changes.Modified.Remove(elementId);
                if (!changes.Added.Remove(elementId))
                {
                    changes.Deleted.Add(elementId);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown change kind.");
        }
    }

    /// <summary>Sets how an element is counted, learnt later (for example after a rollback restored it).</summary>
    /// <param name="documentKey">The document key.</param>
    /// <param name="elementId">The element id.</param>
    /// <param name="role">The role.</param>
    public void SetRole(string documentKey, long elementId, ElementRole role)
    {
        if (role != ElementRole.Unknown && _documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            changes.Roles[elementId] = role;
        }
    }

    /// <summary>Returns what is known about the deleted elements of a document, for a later commit of the same script.</summary>
    /// <param name="documentKey">The document key.</param>
    /// <returns>Known category, role and detail per deleted id.</returns>
    public IReadOnlyDictionary<long, KnownElement> KnownDeleted(string documentKey)
    {
        if (!_documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            return new Dictionary<long, KnownElement>();
        }

        return changes.Deleted.ToDictionary(
            id => id,
            id => new KnownElement(changes.Categories.GetValueOrDefault(id), changes.Roles.GetValueOrDefault(id), changes.Details.GetValueOrDefault(id)));
    }

    /// <summary>Fills in deleted elements from a dry run of the same script (ids match when nothing else changed between).</summary>
    /// <param name="documentKey">The document key.</param>
    /// <param name="known">What the dry run learnt.</param>
    public void ApplyKnown(string documentKey, IReadOnlyDictionary<long, KnownElement> known)
    {
        ArgumentNullException.ThrowIfNull(known);
        if (!_documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            return;
        }

        foreach (long id in changes.Deleted)
        {
            if (!known.TryGetValue(id, out KnownElement? element))
            {
                continue;
            }

            if (element.Category is not null)
            {
                changes.Categories.TryAdd(id, element.Category);
            }

            if (element.Role != ElementRole.Unknown)
            {
                changes.Roles.TryAdd(id, element.Role);
            }

            if (element.Detail is not null)
            {
                changes.Details.TryAdd(id, element.Detail);
            }
        }
    }

    /// <summary>Gets the deleted ids of a document whose category is still unknown.</summary>
    /// <param name="documentKey">The document key.</param>
    /// <returns>The ids.</returns>
    public IReadOnlyList<long> DeletedWithoutCategory(string documentKey) =>
        _documents.TryGetValue(documentKey, out DocumentChanges? changes)
            ? changes.Deleted.Where(id => !changes.Categories.ContainsKey(id)).ToList()
            : [];

    /// <summary>Sets a category learnt later (for example after a rollback restored a deleted element).</summary>
    /// <param name="documentKey">The document key.</param>
    /// <param name="elementId">The element id.</param>
    /// <param name="category">The category name.</param>
    public void SetCategory(string documentKey, long elementId, string category)
    {
        if (_documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            changes.Categories[elementId] = category;
        }
    }

    /// <summary>Gets the added, modified and deleted counts of a document.</summary>
    /// <param name="documentKey">The document key.</param>
    /// <returns>The counts.</returns>
    public (int Added, int Modified, int Deleted) Counts(string documentKey) =>
        _documents.TryGetValue(documentKey, out DocumentChanges? changes)
            ? (changes.Added.Count, changes.Modified.Count, changes.Deleted.Count)
            : (0, 0, 0);

    /// <summary>Gets the ids that <see cref="WriteTo"/> will list for one kind, so they can be described first.</summary>
    /// <param name="documentKey">The document key.</param>
    /// <param name="kind">The kind of change.</param>
    /// <param name="maxListed">The most elements listed per kind.</param>
    /// <returns>The ids, in ascending order.</returns>
    public IReadOnlyList<long> ListedIds(string documentKey, ChangeKind kind, int maxListed)
    {
        if (!_documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            return [];
        }

        SortedSet<long> source = kind switch
        {
            ChangeKind.Added => changes.Added,
            ChangeKind.Modified => changes.Modified,
            _ => changes.Deleted,
        };
        return source.Where(id => changes.Roles.GetValueOrDefault(id) != ElementRole.Ignored).Take(Math.Max(0, maxListed)).ToList();
    }

    /// <summary>Stores what an element is; its category also feeds the category summary.</summary>
    /// <param name="documentKey">The document key.</param>
    /// <param name="detail">The detail.</param>
    public void SetDetail(string documentKey, ElementDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        if (_documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            changes.Details[detail.Id] = detail;
            if (detail.IsType && changes.Roles.GetValueOrDefault(detail.Id) != ElementRole.Ignored)
            {
                changes.Roles[detail.Id] = ElementRole.Type;
            }

            if (detail.Category is not null)
            {
                changes.Categories[detail.Id] = detail.Category;
            }
        }
    }

    /// <summary>Writes the changes of one document into a result.</summary>
    /// <param name="documentKey">The document key.</param>
    /// <param name="result">The result to fill.</param>
    /// <param name="maxListed">The most elements listed per kind; the run log keeps every id.</param>
    public void WriteTo(string documentKey, RunResult result, int maxListed = DefaultMaxListed)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!_documents.TryGetValue(documentKey, out DocumentChanges? changes))
        {
            return;
        }

        RunChanges target = result.Changes;
        List<long> added = Visible(changes, changes.Added);
        List<long> modified = Visible(changes, changes.Modified);
        List<long> deleted = Visible(changes, changes.Deleted);
        target.Counts.Added = added.Count;
        target.Counts.Modified = modified.Count;
        target.Counts.Deleted = deleted.Count;
        var cut = new List<string>();
        Fill(target.Added, added, changes, maxListed, "added", cut, deletedKind: false);
        Fill(target.Modified, modified, changes, maxListed, "modified", cut, deletedKind: false);
        Fill(target.Deleted, deleted, changes, maxListed, "deleted", cut, deletedKind: true);
        target.KnownDeleted = KnownDeleted(documentKey);
        target.Full = new FullChangeIds(changes.Added.ToList(), changes.Modified.ToList(), changes.Deleted.ToList());
        if (cut.Count > 0)
        {
            target.Truncated = true;
            result.Notes.Add("changes lists are shortened: " + string.Join(", ", cut) + ". changes.counts and changeSummaryByCategory have "
                + "the full totals; call get_run with this runId and full=true for every id.");
        }

        ChangeSummary summary = result.ChangeSummaryByCategory;
        summary.Ignored = changes.Added.Count + changes.Modified.Count + changes.Deleted.Count - added.Count - modified.Count - deleted.Count;
        foreach (long id in added)
        {
            Bucket(summary, changes, id, deletedKind: false).Added++;
        }

        foreach (long id in modified)
        {
            Bucket(summary, changes, id, deletedKind: false).Modified++;
        }

        foreach (long id in deleted)
        {
            Bucket(summary, changes, id, deletedKind: true).Deleted++;
        }
    }

    private static List<long> Visible(DocumentChanges changes, SortedSet<long> ids) =>
        ids.Where(id => changes.Roles.GetValueOrDefault(id) != ElementRole.Ignored).ToList();

    private static string CategoryOf(DocumentChanges changes, long id, bool deletedKind) =>
        changes.Categories.TryGetValue(id, out string? name) ? name : deletedKind ? DeletedUnknownCategory : UnknownCategory;

    private static CategoryCounts Bucket(ChangeSummary summary, DocumentChanges changes, long id, bool deletedKind)
    {
        string category = CategoryOf(changes, id, deletedKind);
        SortedDictionary<string, CategoryCounts> table = changes.Roles.GetValueOrDefault(id) == ElementRole.Type ? summary.Types : summary.Instances;
        if (!table.TryGetValue(category, out CategoryCounts? counts))
        {
            counts = new CategoryCounts();
            table[category] = counts;
        }

        return counts;
    }

    private static void Fill(List<ElementDetail> target, List<long> source, DocumentChanges changes, int maxListed, string label, List<string> cut, bool deletedKind)
    {
        foreach (long id in source.Take(Math.Max(0, maxListed)))
        {
            target.Add(changes.Details.TryGetValue(id, out ElementDetail? detail)
                ? detail
                : new ElementDetail(id, Category: CategoryOf(changes, id, deletedKind), IsType: changes.Roles.GetValueOrDefault(id) == ElementRole.Type));
        }

        if (source.Count > target.Count)
        {
            cut.Add(label + " shows " + target.Count.ToString(CultureInfo.InvariantCulture) + " of " + source.Count.ToString(CultureInfo.InvariantCulture));
        }
    }

    private sealed class DocumentChanges
    {
        public SortedSet<long> Added { get; } = [];

        public SortedSet<long> Modified { get; } = [];

        public SortedSet<long> Deleted { get; } = [];

        public Dictionary<long, string> Categories { get; } = [];

        public Dictionary<long, ElementDetail> Details { get; } = [];

        public Dictionary<long, ElementRole> Roles { get; } = [];

        public bool HasChanges => Added.Count + Modified.Count + Deleted.Count > 0;
    }
}
