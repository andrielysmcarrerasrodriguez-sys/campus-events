using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class IdentitySeedTests
{
    [Theory]
    [InlineData("Testing")]
    [InlineData("Production")]
    public async Task Seed_DoesNothingOutsideDevelopment(string environment)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database, environment);
        using var scope = host.Services.CreateScope();
        await IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration());
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await context.Users.CountAsync());
        Assert.Equal(0, await context.Roles.CountAsync());
    }

    [Theory]
    [InlineData("SeedAccounts:Administrator:Email")]
    [InlineData("SeedAccounts:Administrator:Password")]
    [InlineData("SeedAccounts:Organizer:Email")]
    [InlineData("SeedAccounts:Organizer:Password")]
    public async Task MissingConfiguration_IsRejectedBeforeCreatingRolesOrAccounts(string missing)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database);
        using var scope = host.Services.CreateScope();
        var settings = SeedSettings();
        settings.Remove(missing);
        await Assert.ThrowsAsync<InvalidOperationException>(() => IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration(settings)));
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await context.Roles.CountAsync());
        Assert.Equal(0, await context.Users.CountAsync());
    }

    [Fact]
    public async Task SameNormalizedSeedEmails_AreRejectedBeforeProvisioning()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database);
        using var scope = host.Services.CreateScope();
        var settings = SeedSettings();
        settings["SeedAccounts:Organizer:Email"] = settings["SeedAccounts:Administrator:Email"]!.ToUpperInvariant();
        await Assert.ThrowsAsync<InvalidOperationException>(() => IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration(settings)));
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await context.Roles.CountAsync());
        Assert.Equal(0, await context.Users.CountAsync());
    }

    [Theory]
    [InlineData("Administrator", "Email", false)]
    [InlineData("Administrator", "UserName", false)]
    [InlineData("Administrator", "Email", true)]
    [InlineData("Organizer", "Email", false)]
    [InlineData("Organizer", "UserName", false)]
    public async Task OrdinaryOrLegacyIdentityConflict_IsRejectedWithoutElevation(string accountType, string field, bool normalized)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database);
        using var scope = host.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var address = SeedSettings()["SeedAccounts:" + accountType + ":Email"]!;
        var user = new ApplicationUser
        {
            Id = "unrelated-legacy-user", DisplayName = "Existing student",
            Email = field == "Email" ? address : "other@example.test",
            UserName = field == "UserName" ? address : "other@example.test"
        };
        if (normalized)
        {
            user.NormalizedEmail = user.Email.ToUpperInvariant();
            user.NormalizedUserName = user.UserName.ToUpperInvariant();
        }
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var beforeEmail = user.Email;
        var beforeName = user.UserName;
        await Assert.ThrowsAsync<InvalidOperationException>(() => IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration()));
        context.ChangeTracker.Clear();
        var after = Assert.Single(await context.Users.ToListAsync());
        Assert.Equal(user.Id, after.Id);
        Assert.Equal(beforeEmail, after.Email);
        Assert.Equal(beforeName, after.UserName);
        Assert.Null(after.PasswordHash);
        Assert.Equal(0, await context.Roles.CountAsync());
        Assert.Equal(0, await context.UserRoles.CountAsync());
    }

    [Fact]
    public async Task ReservedAdministratorWithDifferentEmail_IsNotReassigned()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database);
        using var scope = host.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.Users.Add(new ApplicationUser { Id = "seed-administrator-001", DisplayName = "Original", Email = "original@example.test" });
        await context.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration()));
        Assert.Equal("original@example.test", (await context.Users.SingleAsync()).Email);
        Assert.Equal(0, await context.Roles.CountAsync());
    }

    [Fact]
    public async Task ExistingOrganizerEmailCollision_IsRejectedEvenWhenConfiguredAddressChanges()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database);
        using var scope = host.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.Users.AddRange(
            new ApplicationUser { Id = "seed-organizer-001", DisplayName = "Owner", Email = "old@example.test" },
            new ApplicationUser { Id = "another-user", DisplayName = "Other", Email = "OLD@example.test" });
        await context.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration()));
        Assert.Equal(0, await context.Roles.CountAsync());
        Assert.Equal(0, await context.UserRoles.CountAsync());
    }

    [Fact]
    public async Task RepeatedSeed_PreservesIdsAndExistingPasswordsWithoutDuplicateMemberships()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database);
        using var scope = host.Services.CreateScope();
        await IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var administrator = await users.FindByIdAsync("seed-administrator-001");
        var organizer = await users.FindByIdAsync("seed-organizer-001");
        Assert.NotNull(administrator);
        Assert.NotNull(organizer);
        var administratorHash = administrator.PasswordHash;
        var organizerHash = organizer.PasswordHash;
        var settings = SeedSettings();
        settings["SeedAccounts:Administrator:Password"] = "Different-FixturePassword3!";
        settings["SeedAccounts:Organizer:Password"] = "Different-FixturePassword4!";
        await IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration(settings));
        Assert.Equal(administratorHash, administrator.PasswordHash);
        Assert.Equal(organizerHash, organizer.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(administrator, Password));
        Assert.False(await users.CheckPasswordAsync(administrator, settings["SeedAccounts:Administrator:Password"]!));
        Assert.True(await users.IsInRoleAsync(administrator, RoleNames.Administrator));
        Assert.True(await users.IsInRoleAsync(organizer, RoleNames.Organizer));
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await context.Users.CountAsync());
        Assert.Equal(2, await context.Roles.CountAsync());
        Assert.Equal(2, await context.UserRoles.CountAsync());
    }

    [Fact]
    public async Task AlreadyPrivilegedLegacyAdministrator_KeepsOriginalIdAndPassword()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateSeedHost(database);
        using var scope = host.Services.CreateScope();
        var original = await CreateUserAsync(scope.ServiceProvider, "admin@example.test", RoleNames.Administrator, "original-administrator-id");
        var originalHash = original.PasswordHash;
        await IdentitySeedData.SeedAsync(scope.ServiceProvider, SeedConfiguration());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByIdAsync("seed-administrator-001"));
        var retained = await users.FindByIdAsync(original.Id);
        Assert.NotNull(retained);
        Assert.Equal(originalHash, retained.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(retained, Password));
        Assert.True(await users.IsInRoleAsync(retained, RoleNames.Administrator));
        Assert.Equal(2, await users.Users.CountAsync());
    }
}
