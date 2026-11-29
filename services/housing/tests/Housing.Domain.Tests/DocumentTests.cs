namespace Housing.Domain.Tests;

// fake people, papers and numbers only
public class DocumentTests
{
    private static DocumentFile File(string path = "/data/docs/a.jpg") =>
        new(Guid.CreateVersion7(), "a.jpg", "image/jpeg", 1_024, "fake-sha256",
            new FileLocation(LocationKind.Server, path, new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero)));

    private static IdentityCard Card(DateOnly? expiresOn = null) =>
        new(Guid.CreateVersion7(), "000000000003", "Tenant C", new DateOnly(1998, 3, 15), "Nữ", "Việt Nam",
            "Test Province", "3 Test Street", new DateOnly(2021, 6, 1), expiresOn ?? new DateOnly(2038, 3, 15));

    [Fact]
    public void Owner_WithoutPhone_Throws()
    {
        Expect.Rule<PersonException>(PersonException.OwnerNeedsPhone,
            () => new Owner(Guid.CreateVersion7(), "Owner", new ContactDetail(Guid.CreateVersion7(), null, "owner@example.com")));
    }

    [Fact]
    public void ContactDetail_NoPhoneNoEmail_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ContactDetail(Guid.CreateVersion7(), " ", null));
    }

    [Fact]
    public void AddDocument_TwoPhonesAndTwoEmails_KeepsAll()
    {
        var tenant = Fake.Tenant();

        tenant.AddDocument(Fake.Contact("0911111111"));
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), null, "home@example.com"));
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), null, "work@example.com"));

        var contacts = tenant.Documents.OfType<ContactDetail>().ToList();
        Assert.Equal(4, contacts.Count);
        Assert.Equal(2, contacts.Count(contact => contact.Email is not null));
        Assert.All(contacts, contact => Assert.Equal([tenant.Id], contact.HolderIds));
    }

    [Fact]
    public void ContactDetail_Change_ReplacesPhoneAndEmail()
    {
        var contact = Fake.Contact();

        contact.Change("0922222222", "tenant@example.com");

        Assert.Equal("0922222222", contact.Phone);
        Assert.Equal("tenant@example.com", contact.Email);
    }

    [Fact]
    public void AddDocument_IdentityCardOfAnotherPerson_Throws()
    {
        var card = Card();
        Fake.Tenant("Tenant C").AddDocument(card);

        Expect.Rule<PersonException>(PersonException.DocumentHasHolder, () => Fake.Tenant("Tenant D").AddDocument(card));
    }

    [Fact]
    public void IdentityCard_ExpiresBeforeIssued_Throws()
    {
        Expect.Rule<PersonException>(PersonException.DocumentExpiresBeforeStart, () => Card(new DateOnly(2020, 1, 1)));
    }

    [Fact]
    public void ResidenceRegistration_ExpiresBeforeStart_Throws()
    {
        Expect.Rule<PersonException>(PersonException.DocumentExpiresBeforeStart,
            () => new ResidenceRegistration(Guid.CreateVersion7(), "Tenant C", "000000000003", new DateOnly(1998, 3, 15),
                "Room 2, 1 Test Street", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 1), "Test Ward Police", new DateOnly(2026, 12, 20)));
    }

    [Fact]
    public void AddLocation_BackupAndCloud_KeepsEveryCopyOnce()
    {
        var card = Card();
        var file = File();
        card.AddFile(file);
        var savedAt = new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);

        file.AddLocation(new FileLocation(LocationKind.Backup, "/mnt/backup/a.jpg", savedAt));
        file.AddLocation(new FileLocation(LocationKind.Cloud, "https://cloud.example.com/a.jpg", savedAt));
        file.AddLocation(new FileLocation(LocationKind.Cloud, "https://cloud.example.com/a.jpg", savedAt));

        Assert.Same(file, Assert.Single(card.Files));
        Assert.Equal([LocationKind.Server, LocationKind.Backup, LocationKind.Cloud], file.Locations.Select(location => location.Kind));
    }

    [Fact]
    public void RemoveLocation_LastCopy_Throws()
    {
        var file = File();

        Expect.Rule<PersonException>(PersonException.LastFileLocation, () => file.RemoveLocation("/data/docs/a.jpg"));
    }
}
