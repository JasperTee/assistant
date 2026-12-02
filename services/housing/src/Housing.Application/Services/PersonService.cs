namespace Housing.Application.Services;

/// <summary>Use cases for owners, tenants and their documents (<see cref="PersonException"/>). One action per method (ADR-20).</summary>
/// <param name="people">Owners and tenants.</param>
/// <param name="documents">Documents kept by the owner and their tenants.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves a command's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class PersonService(
    IPersonRepository people,
    IDocumentRepository documents,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider time) : HousingService(auditLog, unitOfWork, time)
{
    /// <summary>Add an owner with their phone number as their first contact detail; more can be added as documents.</summary>
    /// <param name="lastName">The owner's family name.</param>
    /// <param name="firstName">The owner's given name with any middle name.</param>
    /// <param name="phone">The phone number: 0 or + first, then digits only.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new owner.</returns>
    public async Task<Owner> AddOwnerAsync(string lastName, string firstName, string phone, CancellationToken cancellationToken)
    {
        Person owner = new Owner(Guid.CreateVersion7(), lastName, firstName, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, phone));
        people.Add((Owner)owner);
        await SaveAsync(owner.Id, owner.Id, cancellationToken);
        return (Owner)owner;
    }

    /// <summary>Add a tenant for an owner; the tenant belongs to that owner.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="lastName">The tenant's family name.</param>
    /// <param name="firstName">The tenant's given name with any middle name.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new tenant.</returns>
    public async Task<Tenant> AddTenantAsync(Guid ownerId, string lastName, string firstName, CancellationToken cancellationToken)
    {
        _ = await people.FindOwnerAsync(ownerId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Person tenant = new Tenant(Guid.CreateVersion7(), lastName, firstName);
        people.Add(ownerId, (Tenant)tenant);
        await SaveAsync(ownerId, tenant.Id, cancellationToken);
        return (Tenant)tenant;
    }

    /// <summary>Remove an owner who has no area and no tenant, with their contact details (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the owner is deleted.</returns>
    public async Task RemoveOwnerAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        Person owner = await people.FindAsync(ownerId, ownerId, cancellationToken) as Owner ?? throw new PersonException(PersonException.PersonNotFound);
        if (await people.HasAreasOrTenantsAsync(ownerId, cancellationToken))
        {
            throw new PersonException(PersonException.OwnerHasData);
        }

        Forget(owner, ((Owner)owner).Remove());
        await SaveAsync(ownerId, ownerId, cancellationToken);
    }

    /// <summary>
    /// Remove one of the owner's tenants who lives in no room and is on no lease in force, with their ID card, registration and contact
    /// details; the leases they signed stay with the owner (ADR-39).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the tenant is deleted.</returns>
    public async Task RemoveTenantAsync(Guid ownerId, Guid tenantId, CancellationToken cancellationToken)
    {
        Person tenant = await people.FindTenantAsync(ownerId, tenantId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Forget(tenant, ((Tenant)tenant).Remove());
        await SaveAsync(ownerId, tenantId, cancellationToken);
    }

    /// <summary>Change the name of the owner or of one of their tenants; the papers they keep still show the name printed on them.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="personId">The owner's own id, or one of their tenants.</param>
    /// <param name="lastName">The family name.</param>
    /// <param name="firstName">The given name with any middle name.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the new name is saved.</returns>
    public async Task RenameAsync(Guid ownerId, Guid personId, string lastName, string firstName, CancellationToken cancellationToken)
    {
        Person person = await people.FindAsync(ownerId, personId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        person.Rename(lastName, firstName);
        await SaveAsync(ownerId, person.Id, cancellationToken);
    }

    /// <summary>Give the owner or one of their tenants a new document: an ID card, a residence registration or a contact detail.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="personId">The owner's own id, or one of their tenants.</param>
    /// <param name="document">The new document; a lease is made by signing it.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the document is saved.</returns>
    public async Task AddDocumentAsync(Guid ownerId, Guid personId, Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document is Lease)
        {
            throw new ArgumentException("A lease is added by signing it.", nameof(document));
        }

        Person person = await people.FindAsync(ownerId, personId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        person.AddDocument(document);
        await SaveAsync(ownerId, document.Id, cancellationToken);
    }

    /// <summary>
    /// Remove a document for everyone who keeps it, with its files; the app deletes the stored copies. A lease in force cannot be
    /// removed, nor the last phone number of the owner or of a tenant on a lease in force (ADR-39).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the document is deleted.</returns>
    public async Task RemoveDocumentAsync(Guid ownerId, Guid documentId, CancellationToken cancellationToken)
    {
        IReadOnlyList<Person> holders = await people.FindHoldersAsync(ownerId, documentId, cancellationToken);
        Document document = holders.SelectMany(holder => holder.Documents).FirstOrDefault(document => document.Id == documentId)
            ?? throw new PersonException(PersonException.DocumentNotFound);
        foreach (Person holder in holders)
        {
            holder.RemoveDocument(document);
        }

        documents.Remove(document);
        await SaveAsync(ownerId, documentId, cancellationToken);
    }

    /// <summary>Replace the value of a contact detail, keeping its kind; it must fit the kind (ADR-28).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="contactId">The contact detail.</param>
    /// <param name="value">The new number, address or text.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangeContactAsync(Guid ownerId, Guid contactId, string value, CancellationToken cancellationToken)
    {
        Document contact = await documents.FindAsync<ContactDetail>(ownerId, contactId, cancellationToken)
            ?? throw new PersonException(PersonException.DocumentNotFound);
        ((ContactDetail)contact).Change(value);
        await SaveAsync(ownerId, contact.Id, cancellationToken);
    }

    /// <summary>Link a stored file (a scan, a PDF) to a document.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="file">The file, with its first stored copy.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the link is saved.</returns>
    public async Task AddFileAsync(Guid ownerId, Guid documentId, DocumentFile file, CancellationToken cancellationToken)
    {
        Document document = await FindDocumentAsync(ownerId, documentId, cancellationToken);
        document.AddFile(file);
        await SaveAsync(ownerId, document.Id, cancellationToken);
    }

    /// <summary>Remove a file from a document; the app deletes its stored copies (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveFileAsync(Guid ownerId, Guid documentId, Guid fileId, CancellationToken cancellationToken)
    {
        Document document = await FindDocumentAsync(ownerId, documentId, cancellationToken);
        document.RemoveFile(fileId);
        await SaveAsync(ownerId, fileId, cancellationToken);
    }

    /// <summary>Record another copy of a document's file, such as a backup or a cloud copy.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="location">Where the copy is.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the copy is recorded.</returns>
    public async Task AddFileLocationAsync(Guid ownerId, Guid documentId, Guid fileId, FileLocation location, CancellationToken cancellationToken)
    {
        DocumentFile file = await FindFileAsync(ownerId, documentId, fileId, cancellationToken);
        file.AddLocation(location);
        await SaveAsync(ownerId, file.Id, cancellationToken);
    }

    /// <summary>Forget a copy of a document's file; the last copy cannot be forgotten.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="path">The copy's path.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveFileLocationAsync(Guid ownerId, Guid documentId, Guid fileId, string path, CancellationToken cancellationToken)
    {
        DocumentFile file = await FindFileAsync(ownerId, documentId, fileId, cancellationToken);
        file.RemoveLocation(path);
        await SaveAsync(ownerId, file.Id, cancellationToken);
    }

    // delete the person and the documents that went with them
    private void Forget(Person person, IReadOnlyList<Document> theirs)
    {
        foreach (Document document in theirs)
        {
            documents.Remove(document);
        }

        people.Remove(person);
    }

    private async Task<Document> FindDocumentAsync(Guid ownerId, Guid documentId, CancellationToken cancellationToken) =>
        await documents.FindAsync<Document>(ownerId, documentId, cancellationToken) ?? throw new PersonException(PersonException.DocumentNotFound);

    private async Task<DocumentFile> FindFileAsync(Guid ownerId, Guid documentId, Guid fileId, CancellationToken cancellationToken)
    {
        Document document = await FindDocumentAsync(ownerId, documentId, cancellationToken);
        return document.Files.FirstOrDefault(file => file.Id == fileId) ?? throw new PersonException(PersonException.FileNotFound);
    }
}
