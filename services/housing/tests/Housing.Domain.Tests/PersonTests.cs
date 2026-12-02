namespace Housing.Domain.Tests;

// fake people and papers only
public class PersonTests
{
    [Fact]
    public void Rename_NewName_ChangesThePersonButNotTheirPapers()
    {
        Person tenant = Fake.Tenant();
        Document card = new IdentityCard(Guid.CreateVersion7(), "000000000002", "Tenant", "A", new DateOnly(2000, 1, 1), "Female",
            "Vietnam", "Test Province", "2 Test Street", new DateOnly(2021, 6, 1), new DateOnly(2040, 1, 1));
        tenant.AddDocument(card);

        tenant.Rename(" Tenant ", " B C ");

        Assert.Equal(("Tenant", "B C"), (tenant.LastName, tenant.FirstName));
        Assert.Equal(("Tenant", "A"), (((IdentityCard)card).LastName, ((IdentityCard)card).FirstName));
    }

    [Fact]
    public void Rename_EmptyFirstName_Throws()
    {
        Person owner = Fake.Owner();

        Assert.Throws<ArgumentException>(() => owner.Rename("Owner", " "));
    }
}
