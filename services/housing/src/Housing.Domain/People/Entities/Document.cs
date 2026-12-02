namespace Housing.Domain.People.Entities;

/// <summary>
/// The electronic copy of a paper: every field written on it, plus links to its scans (ADR-20). People keep documents in
/// <see cref="Person.Documents"/>; a lease is kept by the owner and its tenants, every other kind by one person only.
/// Every personal field and every file is stored encrypted and never sent to an LLM or to Telegram, except a photo of an ID card that the LLM reads once (ADR-22).
/// </summary>
public abstract class Document
{
    private readonly List<DocumentFile> _files = [];
    private readonly List<Person> _holders = [];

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
    public IReadOnlyList<Guid> HolderIds => _holders.Select(holder => holder.Id).ToList();

    /// <summary>How many people may keep this kind of document.</summary>
    protected virtual int MaxHolders => 1;

    /// <summary>Attach a scan or a PDF of the paper.</summary>
    /// <param name="file">The stored file.</param>
    public void AddFile(DocumentFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        _files.Add(file);
    }

    /// <summary>Remove a scan or a PDF; the app deletes its stored copies (ADR-39).</summary>
    /// <param name="fileId">The file.</param>
    public void RemoveFile(Guid fileId)
    {
        DocumentFile file = _files.Find(file => file.Id == fileId) ?? throw new PersonException(PersonException.FileNotFound);
        _files.Remove(file);
    }

    internal void RemoveHolder(Person person) => _holders.Remove(person);

    internal void AddHolder(Person person)
    {
        if (_holders.Contains(person))
        {
            return;
        }

        if (_holders.Count >= MaxHolders)
        {
            throw new PersonException(PersonException.DocumentHasHolder);
        }

        _holders.Add(person);
    }
}
