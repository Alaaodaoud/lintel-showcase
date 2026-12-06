// EXCERPT (unchanged body) from the full private Lintel solution: tests/Lintel.IntegrationTests/TenantAndBillingTests.cs
// Runs against a real PostgreSQL via Testcontainers. The fixture and the application services are not part of this showcase.
// What it proves: a second workspace cannot list or fetch the first workspace's project, a non-member is denied,
// an unset tenant sees nothing, and a write that names another tenant throws before reaching the database.

namespace Lintel.IntegrationTests;

public class TenantIsolationExcerpt
{
    [Fact]
    public async Task Projects_stay_inside_their_workspace()
    {
        await _fixture.ResetAsync();
        var ada = await _fixture.CreateUserAsync("ada@example.com");
        var ben = await _fixture.CreateUserAsync("ben@example.com");

        _fixture.Act(ada);
        var alpha = await Orgs().CreateAsync("Alpha Studio", "alpha");
        var secret = await Projects().CreateAsync(alpha.Slug, new ProjectDraft("Alpha ledger", "Private to Alpha", ProjectStatus.Active, null));

        _fixture.Act(ben);
        var beta = await Orgs().CreateAsync("Beta Studio", "beta");
        Assert.Empty(await Projects().ListAsync(beta.Slug));
        Assert.Null(await Projects().FindAsync(beta.Slug, secret.Id));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Projects().ListAsync(alpha.Slug));

        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UseTenant(Guid.Empty);
        Assert.Empty(await db.Projects.ToListAsync());

        db.UseTenant(beta.Id);
        Assert.Empty(await db.Projects.ToListAsync());

        db.UseTenant(alpha.Id);
        var visible = await db.Projects.ToListAsync();
        Assert.Single(visible);
        Assert.Equal(secret.Id, visible[0].Id);

        db.Projects.Add(new Project
        {
            Id = Guid.NewGuid(),
            OrganizationId = beta.Id,
            Name = "Smuggled",
            Summary = "Should not persist",
            CreatedByUserId = ben.Id,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await Assert.ThrowsAsync<TenantAccessException>(() => db.SaveChangesAsync());
    }
}
