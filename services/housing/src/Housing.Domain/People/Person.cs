namespace Housing.Domain.People;

/// <summary>
/// A person in the housing area: an owner or a tenant. Tenants do not sign in, so this is not a user account (ADR-12).
/// Everything else about a person (ID card, contact detail, residence registration, leases) is a <see cref="Document"/> they keep (ADR-20).
/// </summary>
public abstract class Person
{
    private readonly List<Document> _documents = [];

    /// <summary>Create a person; the name must not be empty.</summary>
    /// <param name="id">The person's id.</param>
    /// <param name="name">The person's full name; stored encrypted.</param>
    protected Person(Guid id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name.Trim();
    }

    /// <summary>The person's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The person's full name.</summary>
    public string Name { get; }

    /// <summary>Every document this person keeps, in the order they were added.</summary>
    public IReadOnlyList<Document> Documents => _documents.AsReadOnly();

    /// <summary>How to reach this person, or null if not known.</summary>
    public ContactDetail? ContactDetail => _documents.OfType<ContactDetail>().FirstOrDefault();

    /// <summary>Keep a document. A lease can be kept by several people; every other kind by this person only, and a person has one contact detail.</summary>
    /// <param name="document">The document.</param>
    public void AddDocument(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (_documents.Contains(document))
        {
            return;
        }

        if (document is ContactDetail && ContactDetail is not null)
        {
            throw new PersonException(PersonException.SecondContactDetail);
        }

        document.AddHolder(Id);
        _documents.Add(document);
    }
}
