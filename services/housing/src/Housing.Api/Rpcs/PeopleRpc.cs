using Google.Protobuf.WellKnownTypes;
using Housing.Api.Wire;

namespace Housing.Api.Rpcs;

/// <summary>Small tasks for owners, tenants and their papers (tier 2, ADR-42).</summary>
/// <param name="people">The person service.</param>
public sealed class PeopleRpc(PersonService people) : Contracts.People.PeopleBase
{
    /// <summary>The one call with no "owner-id" header: it makes the owner, and the app keeps the id it returns (ADR-46).</summary>
    /// <param name="request">The owner's name and phone.</param>
    /// <param name="context">The call.</param>
    /// <returns>The owner, with their id.</returns>
    public override async Task<Contracts.Person> AddOwner(Contracts.AddOwnerRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        Person owner = await people.AddOwnerAsync(request.LastName, request.FirstName, request.Phone, context.CancellationToken);
        return owner.ToMessage();
    }

    public override async Task<Empty> RemoveOwner(Empty request, ServerCallContext context)
    {
        await people.RemoveOwnerAsync(context.OwnerId(), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Person> AddTenant(Contracts.AddTenantRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Person tenant = await people.AddTenantAsync(context.OwnerId(), request.LastName, request.FirstName, context.CancellationToken);
        return tenant.ToMessage();
    }

    public override async Task<Empty> RemoveTenant(Contracts.RemoveTenantRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await people.RemoveTenantAsync(context.OwnerId(), request.TenantId.Id("tenant_id"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> Rename(Contracts.RenameRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await people.RenameAsync(context.OwnerId(), request.PersonId.Id("person_id"), request.LastName, request.FirstName, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Document> AddDocument(Contracts.AddDocumentRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Document document = request.DocumentCase switch
        {
            Contracts.AddDocumentRequest.DocumentOneofCase.IdentityCard => request.IdentityCard.ToIdentityCard(),
            Contracts.AddDocumentRequest.DocumentOneofCase.ResidenceRegistration => request.ResidenceRegistration.ToRegistration(),
            Contracts.AddDocumentRequest.DocumentOneofCase.ContactDetail => request.ContactDetail.ToContact(),
            _ => throw new ArgumentException("document must be set.", nameof(request)),
        };
        await people.AddDocumentAsync(context.OwnerId(), request.PersonId.Id("person_id"), document, context.CancellationToken);
        return document.ToMessage();
    }

    public override async Task<Empty> RemoveDocument(Contracts.RemoveDocumentRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await people.RemoveDocumentAsync(context.OwnerId(), request.DocumentId.Id("document_id"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> ChangeContact(Contracts.ChangeContactRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await people.ChangeContactAsync(context.OwnerId(), request.ContactId.Id("contact_id"), request.Value, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.DocumentFile> AddFile(Contracts.AddFileRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        DocumentFile file = request.File.Required("file").ToFile();
        await people.AddFileAsync(context.OwnerId(), request.DocumentId.Id("document_id"), file, context.CancellationToken);
        return file.ToMessage();
    }

    public override async Task<Empty> RemoveFile(Contracts.RemoveFileRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await people.RemoveFileAsync(context.OwnerId(), request.DocumentId.Id("document_id"), request.FileId.Id("file_id"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> AddFileLocation(Contracts.AddFileLocationRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await people.AddFileLocationAsync(
            context.OwnerId(),
            request.DocumentId.Id("document_id"),
            request.FileId.Id("file_id"),
            request.Location.Required("location").ToLocation(),
            context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RemoveFileLocation(Contracts.RemoveFileLocationRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await people.RemoveFileLocationAsync(
            context.OwnerId(), request.DocumentId.Id("document_id"), request.FileId.Id("file_id"), request.Path, context.CancellationToken);
        return new Empty();
    }
}
