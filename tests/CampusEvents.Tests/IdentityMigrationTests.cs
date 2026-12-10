using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class IdentityMigrationTests
{
    [Fact]
    public async Task PopulatedLegacyCatalog_UpgradesAndSeedsWithoutChangingIdsOwnersOrEventData()
    {
        // Fresh fixture-owned SQL database, deliberately stopped at the pre-Identity schema.
        // No personal database is read, copied, migrated or restored.
        await using var database = await IsolatedSqlServerDatabase.CreateAsync(legacyCatalogOnly: true);
        await using (var connection = new SqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand("""
                INSERT INTO dbo.AspNetUsers (Id, DisplayName) VALUES
                    ('seed-organizer-001', 'Legacy owner'), ('legacy-other', 'Legacy other user');
                INSERT INTO dbo.Categories (Name) VALUES ('Legacy Academic'), ('Legacy Social');
                INSERT INTO dbo.Events (Title, Description, Location, StartDateTime, EndDateTime, Capacity, Status, CreatedAt, CategoryId, OrganizerId)
                VALUES ('Legacy published', 'Preserve this description', 'Library', '2026-05-01T12:00:00', '2026-05-01T14:00:00', 25, 1, '2026-04-01T12:00:00', 1, 'seed-organizer-001'),
                       ('Legacy draft', 'Preserve the second record', 'Hall', '2026-05-02T12:00:00', '2026-05-02T14:00:00', 10, 0, '2026-04-01T12:00:00', 2, 'seed-organizer-001');
                """, connection);
            await command.ExecuteNonQueryAsync();
        }
        var before = await SnapshotAsync(database.ConnectionString);
        await using (var migrate = database.CreateContext())
        {
            Assert.Single(await migrate.Database.GetAppliedMigrationsAsync());
            await migrate.Database.MigrateAsync();
            Assert.Equal(4, (await migrate.Database.GetAppliedMigrationsAsync()).Count());
        }
        Assert.Equal(before, await SnapshotAsync(database.ConnectionString));

        using (var seedHost = CreateSeedHost(database))
        using (var scope = seedHost.Services.CreateScope())
        {
            await IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration());
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var owner = await users.FindByIdAsync("seed-organizer-001");
            Assert.NotNull(owner);
            Assert.Equal("ORGANIZER@EXAMPLE.TEST", owner.NormalizedEmail);
            Assert.Equal("ORGANIZER@EXAMPLE.TEST", owner.NormalizedUserName);
            Assert.False(string.IsNullOrEmpty(owner.SecurityStamp));
            Assert.True(await users.HasPasswordAsync(owner));
            Assert.True(await users.IsInRoleAsync(owner, RoleNames.Organizer));
            Assert.Equal(3, await users.Users.CountAsync()); // two retained users, one explicit classroom Administrator
            var other = await users.FindByIdAsync("legacy-other");
            Assert.NotNull(other);
            Assert.Null(other.PasswordHash);
            Assert.Empty(await users.GetRolesAsync(other));
        }
        await using (var verify = database.CreateContext())
        {
            Assert.Equal(new[] { 1, 2 }, await verify.Events.OrderBy(e => e.Id).Select(e => e.Id).ToArrayAsync());
            Assert.All(await verify.Events.ToListAsync(), item => Assert.Equal("seed-organizer-001", item.OrganizerId));
            Assert.Equal(2, await verify.Categories.CountAsync());
            Assert.Equal(new[] { "Legacy published", "Legacy draft" }, await verify.Events.OrderBy(e => e.Id).Select(e => e.Title).ToArrayAsync());
        }
        using var host = CreateHost(database);
        using var browser = Browser(host);
        using var login = await LoginAsync(browser, "organizer@example.test", "FixtureOnly-Organizer2!");
        Redirect(login);
        using var manage = await browser.GetAsync("/Events/Manage");
        Assert.Equal(System.Net.HttpStatusCode.OK, manage.StatusCode);
        var html = await manage.Content.ReadAsStringAsync();
        Assert.Contains("Legacy published", html);
        Assert.Contains("Legacy draft", html);
    }

    private static async Task<string> SnapshotAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT (
                SELECT JSON_QUERY((SELECT Id, DisplayName FROM dbo.AspNetUsers ORDER BY Id FOR JSON PATH)) AS Users,
                       JSON_QUERY((SELECT Id, Name FROM dbo.Categories ORDER BY Id FOR JSON PATH)) AS Categories,
                       JSON_QUERY((SELECT Id, Title, Description, Location, StartDateTime, EndDateTime, Capacity, Status, CreatedAt, CategoryId, OrganizerId
                                   FROM dbo.Events ORDER BY Id FOR JSON PATH)) AS Events
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
            );
            """, connection);
        return Assert.IsType<string>(await command.ExecuteScalarAsync());
    }
}
