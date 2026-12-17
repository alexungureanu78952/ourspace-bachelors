using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class ProfileDirectoryApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task SearchIsAuthenticatedRankedCaseInsensitiveAndExcludesSelfAndInactiveAccounts()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        var caller = Guid.NewGuid();
        var exact = Guid.NewGuid();
        var handlePrefix = Guid.NewGuid();
        var displayPrefix = Guid.NewGuid();
        var handleContains = Guid.NewGuid();
        var suspended = Guid.NewGuid();
        var deletionRequested = Guid.NewGuid();
        using var callerClient = Client(factory, caller);
        await CreateAsync(callerClient, caller, "Caller Person", "caller-person");
        await CreateAsync(Client(factory, exact), exact, "Zed", "maria");
        await CreateAsync(Client(factory, handlePrefix), handlePrefix, "Maria P", "maria-p");
        await CreateAsync(Client(factory, displayPrefix), displayPrefix, "Maria D", "someone");
        await CreateAsync(Client(factory, handleContains), handleContains, "P", "p-maria");
        await CreateAsync(Client(factory, suspended), suspended, "Maria Suspended", "maria-s");
        await CreateAsync(Client(factory, deletionRequested), deletionRequested, "Maria Deleted", "maria-d");
        await using (var database = Context())
        {
            database.AccountStatusProjections.AddRange(
                new AccountStatusProjection
                {
                    AccountId = suspended,
                    Status = "Suspended",
                    Version = 2,
                    UpdatedAt = DateTimeOffset.UtcNow,
                },
                new AccountStatusProjection
                {
                    AccountId = deletionRequested,
                    Status = "DeletionRequested",
                    Version = 2,
                    UpdatedAt = DateTimeOffset.UtcNow,
                });
            await database.SaveChangesAsync();
        }

        using var search = await callerClient.GetAsync("/api/v1/profiles/search?q=Maria");
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        var results = await search.Content.ReadFromJsonAsync<List<ProfileSummary>>();
        Assert.NotNull(results);
        Assert.Equal(
            ["maria", "maria-p", "someone", "p-maria"],
            results.Select(item => item.Handle).ToArray());
        Assert.Equal(
            [exact, handlePrefix, displayPrefix, handleContains],
            results.Select(item => item.OwnerId).ToArray());
        Assert.All(results, item => Assert.Null(item.AvatarAssetId));
        Assert.All(results, item => Assert.False(string.IsNullOrWhiteSpace(item.DisplayName)));

        using var atPrefix = await callerClient.GetAsync("/api/v1/profiles/search?q=%40MARIA");
        Assert.Equal(HttpStatusCode.OK, atPrefix.StatusCode);
        var atResults = await atPrefix.Content.ReadFromJsonAsync<List<ProfileSummary>>();
        Assert.Equal("maria", atResults![0].Handle);

        using var displayQuery = await callerClient.GetAsync("/api/v1/profiles/search?q=Maria%20P");
        Assert.Equal(HttpStatusCode.OK, displayQuery.StatusCode);
        var displayResults = await displayQuery.Content.ReadFromJsonAsync<List<ProfileSummary>>();
        Assert.Equal([handlePrefix], displayResults!.Select(item => item.OwnerId).ToArray());

        using var self = await callerClient.GetAsync("/api/v1/profiles/search?q=Caller");
        Assert.Equal(HttpStatusCode.OK, self.StatusCode);
        Assert.Empty((await self.Content.ReadFromJsonAsync<List<ProfileSummary>>())!);

        using var tooShort = await callerClient.GetAsync("/api/v1/profiles/search?q=M");
        Assert.Equal(HttpStatusCode.OK, tooShort.StatusCode);
        Assert.Empty((await tooShort.Content.ReadFromJsonAsync<List<ProfileSummary>>())!);

        using var wildcard = await callerClient.GetAsync("/api/v1/profiles/search?q=%25");
        Assert.Equal(HttpStatusCode.OK, wildcard.StatusCode);
        Assert.Empty((await wildcard.Content.ReadFromJsonAsync<List<ProfileSummary>>())!);

        using var tooLong = await callerClient.GetAsync(
            "/api/v1/profiles/search?q=" + new string('m', 101));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);

        using var anonymous = factory.CreateClient();
        using var unauthenticated = await anonymous.GetAsync("/api/v1/profiles/search?q=Maria");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        factory.Eligibility.Outcome = AccountEligibilityOutcome.Ineligible;
        using var ineligible = await callerClient.GetAsync("/api/v1/profiles/search?q=Maria");
        Assert.Equal(HttpStatusCode.Unauthorized, ineligible.StatusCode);
    }

    [Fact]
    public async Task SummariesAreBoundedMinimalAndOnlyReturnActiveProfiles()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        var caller = Guid.NewGuid();
        var active = Guid.NewGuid();
        var suspended = Guid.NewGuid();
        using var callerClient = Client(factory, caller);
        await CreateAsync(callerClient, caller, "Caller", "caller");
        await CreateAsync(Client(factory, active), active, "Active User", "active-user");
        await CreateAsync(Client(factory, suspended), suspended, "Suspended User", "suspended-user");
        await using (var database = Context())
        {
            database.AccountStatusProjections.Add(new AccountStatusProjection
            {
                AccountId = suspended,
                Status = "Suspended",
                Version = 2,
                UpdatedAt = DateTimeOffset.UtcNow,
            });
            await database.SaveChangesAsync();
        }

        using var summaries = await callerClient.PostAsJsonAsync(
            "/api/v1/profiles/summaries", new { ownerIds = new[] { active, suspended, active, Guid.NewGuid() } });
        Assert.Equal(HttpStatusCode.OK, summaries.StatusCode);
        var body = await summaries.Content.ReadAsStringAsync();
        Assert.DoesNotContain("email", body, StringComparison.OrdinalIgnoreCase);
        var items = JsonSerializer.Deserialize<List<ProfileSummary>>(body, Json);
        Assert.NotNull(items);
        var item = Assert.Single(items!);
        Assert.Equal(active, item.OwnerId);
        Assert.Equal("active-user", item.Handle);
        Assert.Equal("Active User", item.DisplayName);

        using var empty = await callerClient.PostAsJsonAsync(
            "/api/v1/profiles/summaries", new { ownerIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty((await empty.Content.ReadFromJsonAsync<List<ProfileSummary>>())!);

        using var tooMany = await callerClient.PostAsJsonAsync(
            "/api/v1/profiles/summaries", new { ownerIds = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray() });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        using var emptyId = await callerClient.PostAsJsonAsync(
            "/api/v1/profiles/summaries", new { ownerIds = new[] { Guid.Empty } });
        Assert.Equal(HttpStatusCode.BadRequest, emptyId.StatusCode);
        using var missing = await callerClient.PostAsJsonAsync(
            "/api/v1/profiles/summaries", new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var anonymous = factory.CreateClient();
        using var unauthenticated = await anonymous.PostAsJsonAsync(
            "/api/v1/profiles/summaries", new { ownerIds = new[] { active } });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }

    private static HttpClient Client(ProfileApiFactory factory, Guid accountId)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", accountId.ToString("D"));
        return client;
    }

    private static async Task CreateAsync(
        HttpClient client, Guid owner, string displayName, string handle)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/v1/profiles/", new { displayName, handle });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private ProfilesDbContext Context() =>
        new(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(postgres.ProfilesConnection).Options);
}
