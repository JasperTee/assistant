namespace Housing.Domain.Documents;

/// <summary>
/// The electronic copy of a paper: every field written on it, plus links to its scans (ADR-20). People keep documents in
/// <see cref="Person.Documents"/>; a lease is kept by the owner and its tenants, every other kind by one person only.
/// Every personal field and every file is stored encrypted and never sent to an LLM or to Telegram.
/// </summary>
public abstract class Document
{
    private readonly List<DocumentFile> _files = [];
    private readonly List<Guid> _holderIds = [];

    /// <summary>Create a document with no files yet.</summary>
    /// <param name="id">The document's id.</param>
    protected Document(Guid id)
    {
        Id = id;
    }

    /// <summary>The document's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The scans and PDFs of the paper, in the order they were added.</summary>
    public IReadOnlyList<DocumentFile> Files => _files.AsReadOnly();

    /// <summary>The people who keep this document.</summary>
    public IReadOnlyList<Guid> HolderIds => _holderIds.AsReadOnly();

    /// <summary>How many people may keep this kind of document.</summary>
    protected virtual int MaxHolders => 1;

    /// <summary>Attach a scan or a PDF of the paper.</summary>
    /// <param name="file">The stored file.</param>
    public void AddFile(DocumentFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        _files.Add(file);
    }

    internal void AddHolder(Guid personId)
    {
        if (_holderIds.Contains(personId))
        {
            return;
        }

        if (_holderIds.Count >= MaxHolders)
        {
            throw new PersonException(PersonException.DocumentHasHolder);
        }

        _holderIds.Add(personId);
    }
}
