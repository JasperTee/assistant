namespace Housing.Domain.Tests;

// fake people, papers and numbers only
public class DocumentTests
{
    private static DocumentFile File(string path = "/data/docs/a.jpg") =>
        new(Guid.CreateVersion7(), "image/jpeg", 1_024, "fake-sha256",
            new FileLocation(LocationKind.Server, path, new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero)));

    private static IdentityCard Card(DateOnly? expiresOn = null) =>
        new(Guid.CreateVersion7(), "000000000003", "Tenant C", new DateOnly(1998, 3, 15), "Female", "Vietnam",
            "Test Province", "3 Test Street", new DateOnly(2021, 6, 1), expiresOn ?? new DateOnly(2038, 3, 15));

    [Fact]
    public void Owner_FirstContactNotAPhone_Throws()
    {
        Expect.Rule<PersonException>(PersonException.OwnerNeedsPhone,
            () => new Owner(Guid.CreateVersion7(), "Owner", new ContactDetail(Guid.CreateVersion7(), ContactKind.Email, "owner@example.com")));
    }

    [Theory]
    [InlineData(ContactKind.Phone, "0911111111")]
    [InlineData(ContactKind.Phone, "+84911111111")]
    [InlineData(ContactKind.Zalo, "0911111111")]
    [InlineData(ContactKind.Email, "tenant@example.com")]
    [InlineData(ContactKind.Other, "facebook.com/tenant.a")]
    public void ContactDetail_ValueFitsItsKind_Kept(ContactKind kind, string value)
    {
        Document contact = new ContactDetail(Guid.CreateVersion7(), kind, $" {value} ");

        Assert.Equal(kind, ((ContactDetail)contact).Kind);
        Assert.Equal(value, ((ContactDetail)contact).Value);
    }

    [Theory]
    [InlineData(ContactKind.Phone, "0911 111 111")]  // spaces
    [InlineData(ContactKind.Phone, "0911.111.111")]  // dots
    [InlineData(ContactKind.Phone, "09abc11111")]    // letters
    [InlineData(ContactKind.Phone, "911111111")]     // starts with neither 0 nor +
    [InlineData(ContactKind.Zalo, "tenant.a")]       // Zalo is a phone number
    [InlineData(ContactKind.Email, "tenant.example.com")]
    [InlineData(ContactKind.Email, "tenant@example")]
    public void ContactDetail_ValueDoesNotFitItsKind_Throws(ContactKind kind, string value)
    {
        Expect.Rule<PersonException>(PersonException.ContactValueInvalid, () => new ContactDetail(Guid.CreateVersion7(), kind, value));
    }

    [Fact]
    public void ContactDetail_EmptyValue_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ContactDetail(Guid.CreateVersion7(), ContactKind.Other, " "));
    }

    [Fact]
    public void AddDocument_TwoPhonesAndTwoEmails_KeepsAll()
    {
        Person tenant = Fake.Tenant();

        tenant.AddDocument(Fake.Contact("0911111111"));
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Email, "home@example.com"));
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Email, "work@example.com"));

        List<ContactDetail> contacts = tenant.Documents.OfType<ContactDetail>().ToList();
        Assert.Equal(4, contacts.Count);
        Assert.Equal(2, contacts.Count(contact => contact.Kind == ContactKind.Phone));
        Assert.All(contacts, contact => Assert.Equal([tenant.Id], contact.HolderIds));
    }

    [Fact]
    public void ContactDetail_Change_ReplacesTheValueAndKeepsTheKind()
    {
        Document contact = Fake.Contact();

        ((ContactDetail)contact).Change("0922222222");

        Assert.Equal("0922222222", ((ContactDetail)contact).Value);
        Assert.Equal(ContactKind.Phone, ((ContactDetail)contact).Kind);
        Expect.Rule<PersonException>(PersonException.ContactValueInvalid, () => ((ContactDetail)contact).Change("tenant@example.com"));
    }

    [Fact]
    public void AddDocument_IdentityCardOfAnotherPerson_Throws()
    {
        Document card = Card();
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
        Document card = Card();
        DocumentFile file = File();
        card.AddFile(file);
        DateTimeOffset savedAt = new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);

        file.AddLocation(new FileLocation(LocationKind.Backup, "/mnt/backup/a.jpg", savedAt));
        file.AddLocation(new FileLocation(LocationKind.Cloud, "https://cloud.example.com/a.jpg", savedAt));
        file.AddLocation(new FileLocation(LocationKind.Cloud, "https://cloud.example.com/a.jpg", savedAt));

        Assert.Same(file, Assert.Single(card.Files));
        Assert.Equal([LocationKind.Server, LocationKind.Backup, LocationKind.Cloud], file.Locations.Select(location => location.Kind));
    }

    [Fact]
    public void RemoveLocation_LastCopy_Throws()
    {
        DocumentFile file = File();

        Expect.Rule<PersonException>(PersonException.LastFileLocation, () => file.RemoveLocation("/data/docs/a.jpg"));
    }
}
