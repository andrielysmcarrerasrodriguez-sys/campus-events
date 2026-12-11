using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CampusEvents.Data;

public static class IdentitySeedData
{
    private const string ExistingOrganizerId = "seed-organizer-001";
    private const string ClassroomAdministratorId = "seed-administrator-001";

    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        if (!services.GetRequiredService<IHostEnvironment>().IsDevelopment()) return;

        var administratorEmail = configuration["SeedAccounts:Administrator:Email"];
        var administratorPassword = configuration["SeedAccounts:Administrator:Password"];
        var organizerEmail = configuration["SeedAccounts:Organizer:Email"];
        var organizerPassword = configuration["SeedAccounts:Organizer:Password"];
        if (string.IsNullOrWhiteSpace(administratorEmail) || string.IsNullOrWhiteSpace(administratorPassword)
            || string.IsNullOrWhiteSpace(organizerEmail) || string.IsNullOrWhiteSpace(organizerPassword))
            throw new InvalidOperationException("Configure both classroom accounts in Development user secrets.");

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var administratorIdentity = users.NormalizeEmail(administratorEmail);
        var organizerIdentity = users.NormalizeEmail(organizerEmail);
        if (string.Equals(administratorIdentity, organizerIdentity, StringComparison.Ordinal))
            throw new InvalidOperationException("Administrator and Organizer seed emails must be different.");

        var context = services.GetRequiredService<ApplicationDbContext>();
        var identifiers = await context.Users.AsNoTracking()
            .Select(user => new { user.Id, user.Email, user.UserName }).ToListAsync();
        var administrator = await users.FindByIdAsync(ClassroomAdministratorId);
        var organizer = await users.FindByIdAsync(ExistingOrganizerId);
        if (administrator is not null && users.NormalizeEmail(administrator.Email ?? "") != administratorIdentity)
            throw new InvalidOperationException("Classroom Administrator email differs from the configured address.");

        var administratorMatches = identifiers.Where(account =>
            users.NormalizeEmail(account.Email ?? "") == administratorIdentity ||
            users.NormalizeName(account.UserName ?? "") == users.NormalizeName(administratorEmail)).ToList();

        // Older CEMS seeds used a generated Administrator ID. Preserve an existing
        // privileged identity, but never elevate an ordinary email-matching account.
        if (administrator is null && administratorMatches.Count == 1)
        {
            var candidate = await users.FindByIdAsync(administratorMatches[0].Id);
            if (candidate is not null && candidate.Id != ExistingOrganizerId &&
                users.NormalizeEmail(candidate.Email ?? "") == administratorIdentity &&
                users.NormalizeName(candidate.UserName ?? "") == users.NormalizeName(administratorEmail) &&
                await users.IsInRoleAsync(candidate, RoleNames.Administrator))
                administrator = candidate;
        }

        foreach (var account in identifiers)
        {
            var email = users.NormalizeEmail(account.Email ?? "");
            var name = users.NormalizeName(account.UserName ?? "");
            if ((email == administratorIdentity || name == users.NormalizeName(administratorEmail)) &&
                account.Id != (administrator?.Id ?? ClassroomAdministratorId))
                throw new InvalidOperationException("Administrator identity conflicts with an existing account.");
            if ((email == organizerIdentity || name == users.NormalizeName(organizerEmail)) && account.Id != ExistingOrganizerId)
                throw new InvalidOperationException("Organizer identity conflicts with an existing account.");
        }
        if (!string.IsNullOrWhiteSpace(organizer?.Email) && identifiers.Any(account =>
            account.Id != ExistingOrganizerId &&
            users.NormalizeEmail(account.Email ?? "") == users.NormalizeEmail(organizer.Email)))
            throw new InvalidOperationException("Existing Organizer email belongs to another account.");

        await EnsureRoleAsync(roles, RoleNames.Administrator);
        await EnsureRoleAsync(roles, RoleNames.Organizer);
        administrator = await InitializeAccountAsync(users, administrator, ClassroomAdministratorId,
            administratorEmail, administratorPassword, "CEMS Administrator");
        organizer = await InitializeAccountAsync(users, organizer, ExistingOrganizerId,
            organizerEmail, organizerPassword, "Campus Events Office");
        await EnsureMembershipAsync(users, administrator, RoleNames.Administrator);
        await EnsureMembershipAsync(users, organizer, RoleNames.Organizer);
    }

    private static async Task<ApplicationUser> InitializeAccountAsync(UserManager<ApplicationUser> users,
        ApplicationUser? user, string newId, string email, string password, string displayName)
    {
        if (user is null)
        {
            user = new ApplicationUser { Id = newId, UserName = email, Email = email, DisplayName = displayName };
            EnsureSucceeded(await users.CreateAsync(user, password), "creating a classroom account");
        }
        else
        {
            if (string.IsNullOrEmpty(user.SecurityStamp)) user.SecurityStamp = Guid.NewGuid().ToString();
            user.UserName = email;
            user.Email = email;
            user.DisplayName = displayName;
            EnsureSucceeded(await users.UpdateAsync(user), "updating a classroom identity");
            if (!await users.HasPasswordAsync(user))
                EnsureSucceeded(await users.AddPasswordAsync(user, password), "initializing classroom credentials");
        }
        return user;
    }

    private static async Task EnsureRoleAsync(RoleManager<IdentityRole> roles, string role)
    {
        if (!await roles.RoleExistsAsync(role))
            EnsureSucceeded(await roles.CreateAsync(new IdentityRole(role)), "creating a classroom role");
    }

    private static async Task EnsureMembershipAsync(UserManager<ApplicationUser> users, ApplicationUser user, string role)
    {
        if (!await users.IsInRoleAsync(user, role))
            EnsureSucceeded(await users.AddToRoleAsync(user, role), "assigning a classroom role");
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Identity seeding failed while {operation}: " +
                string.Join("; ", result.Errors.Select(error => error.Description)));
    }
}
