namespace TelegramApp.Infrastructure.Tests;

[Collection("postgres")]
public class PostgresLlmTests(PostgresFixture postgres)
{
    [Fact]
    public async Task AddSpending_SeveralCalls_AddedUpMonthByMonth()
    {
        PostgresLlmSpending spending = new PostgresLlmSpending(postgres);
        DateOnly december = new DateOnly(2026, 12, 1);

        Assert.Equal(0m, await spending.GetAsync(december, CancellationToken.None));
        Assert.Equal(0.018m, await spending.AddAsync(december, 0.018m, CancellationToken.None));
        Assert.Equal(0.0180002m, await spending.AddAsync(december, 0.0000002m, CancellationToken.None));
        Assert.Equal(1m, await spending.AddAsync(new DateOnly(2027, 1, 1), 1m, CancellationToken.None));

        Assert.Equal(0.0180002m, await spending.GetAsync(december, CancellationToken.None));
    }

    [Fact]
    public async Task SaveTranslations_TwoLanguages_EachItsOwn()
    {
        PostgresTranslations translations = new PostgresTranslations(postgres);

        await translations.SaveAsync("fr", new Dictionary<string, string> { ["Yes."] = "Oui." }, CancellationToken.None);
        await translations.SaveAsync("de", new Dictionary<string, string> { ["Yes."] = "Ja." }, CancellationToken.None);
        await translations.SaveAsync("fr", new Dictionary<string, string> { ["No."] = "Non." }, CancellationToken.None);

        Assert.Equal(
            new Dictionary<string, string> { ["Yes."] = "Oui.", ["No."] = "Non." },
            await translations.GetAsync("fr", CancellationToken.None));
    }

    // one test, as the tests share the database: the owner and their rule before anything is saved
    [Fact]
    public async Task HousingOwner_SavedAgainAndTheRuleTurned_OnlyTheLastIdKeptAndTheRuleBesideIt()
    {
        PostgresHousingOwner owners = new PostgresHousingOwner(postgres);
        Guid first = Guid.CreateVersion7(), second = Guid.CreateVersion7();

        Assert.Null(await owners.GetAsync(CancellationToken.None));
        await owners.TurnMoveInsAsync(true, CancellationToken.None);
        Assert.False(await owners.MoveInsOnAsync(CancellationToken.None));
        await owners.SaveAsync(first, CancellationToken.None);
        Assert.Equal(first, await owners.GetAsync(CancellationToken.None));
        await owners.SaveAsync(second, CancellationToken.None);
        Assert.Equal(second, await owners.GetAsync(CancellationToken.None));
        Assert.False(await owners.MoveInsOnAsync(CancellationToken.None));
        await owners.TurnMoveInsAsync(true, CancellationToken.None);
        Assert.True(await owners.MoveInsOnAsync(CancellationToken.None));
        Assert.Equal(second, await owners.GetAsync(CancellationToken.None));
        await owners.TurnMoveInsAsync(false, CancellationToken.None);

        Assert.False(await owners.MoveInsOnAsync(CancellationToken.None));
    }
}
