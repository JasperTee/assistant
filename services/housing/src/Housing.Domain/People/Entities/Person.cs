namespace Housing.Domain.People.Entities;

/// <summary>
/// A person in the housing area: an owner or a tenant. Tenants do not sign in, so this is not a user account (ADR-12).
/// Everything else about a person (ID card, contact detail, residence registration, leases) is a <see cref="Document"/> they keep (ADR-20).
/// </summary>
public abstract class Person
{
    private readonly List<Document> _documents = [];

    /// <summary>Create a person; neither part of the name may be empty.</summary>
    /// <param name="id">The person's id.</param>
    /// <param name="lastName">The family name, such as "Tran"; stored encrypted.</param>
    /// <param name="firstName">The given name with any middle name, such as "Van An"; stored encrypted.</param>
    protected Person(Guid id, string lastName, string firstName)
    {
        Id = id;
        Rename(lastName, firstName);
    }

    /// <summary>The person's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The family name.</summary>
    public string LastName { get; private set; } = null!;

    /// <summary>The given name with any middle name.</summary>
    public string FirstName { get; private set; } = null!;

    /// <summary>Every document this person keeps, in the order they were added.</summary>
    public IReadOnlyList<Document> Documents => _documents.AsReadOnly();

    /// <summary>Change the person's name; the papers they keep still show the name printed on them.</summary>
    /// <param name="lastName">The family name.</param>
    /// <param name="firstName">The given name with any middle name.</param>
    public void Rename(string lastName, string firstName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lastName);
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);
        LastName = lastName.Trim();
        FirstName = firstName.Trim();
    }

    /// <summary>Keep a document. A lease can be kept by several people; every other kind by this person only. A person may keep several contact details (two phones, two emails).</summary>
    /// <param name="document">The document.</param>
    public void AddDocument(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (_documents.Contains(document))
        {
            return;
        }

        document.AddHolder(this);
        _documents.Add(document);
    }

    /// <summary>
    /// Stop keeping a document (ADR-39). A lease in force cannot go: end it first. The last phone number cannot go while the person
    /// needs one: an owner always, a tenant while on a lease in force.
    /// </summary>
    /// <param name="document">A document this person keeps.</param>
    public void RemoveDocument(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!_documents.Contains(document))
        {
            throw new PersonException(PersonException.DocumentNotFound);
        }

        if (document is Lease { IsActive: true })
        {
            throw new RoomException(RoomException.LeaseInForce);
        }

        bool lastPhone = document is ContactDetail { Kind: ContactKind.Phone }
            && !_documents.OfType<ContactDetail>().Any(contact => contact != document && contact.Kind == ContactKind.Phone);
        if (lastPhone)
        {
            EnsureNoPhoneNeeded();
        }

        _documents.Remove(document);
        document.RemoveHolder(this);
    }

    /// <summary>Throw if this person must keep a phone number: a tenant while on a lease in force.</summary>
    protected virtual void EnsureNoPhoneNeeded()
    {
        if (_documents.OfType<Lease>().Any(lease => lease.IsActive))
        {
            throw new RoomException(RoomException.HolderNeedsPhone);
        }
    }

    /// <summary>Let go of every document before the person is removed; a lease stays with the owner and its other tenants.</summary>
    /// <returns>The documents this person kept alone, which go with them.</returns>
    protected IReadOnlyList<Document> LetGoOfDocuments()
    {
        List<Document> own = _documents.Where(document => document is not Lease).ToList();
        foreach (Document document in _documents)
        {
            document.RemoveHolder(this);
        }

        _documents.Clear();
        return own;
    }
}
