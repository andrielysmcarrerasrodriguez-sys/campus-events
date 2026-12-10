using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class EventAuthorizationHttpTests
{
    private const string TargetTitle = "F1 Target Event";
    private const string TargetName = "F1 Private Participant";
    private const string TargetEmail = "private-target@example.test";
    private const string OtherName = "F1 Unrelated Participant";
    private const string OtherEmail = "private-other@example.test";

    [Theory]
    [InlineData("anonymous", EventStatus.Draft, 302)]
    [InlineData("participant", EventStatus.Draft, 403)]
    [InlineData("owner", EventStatus.Draft, 200)]
    [InlineData("owner", EventStatus.Published, 200)]
    [InlineData("owner", EventStatus.Cancelled, 200)]
    [InlineData("foreign", EventStatus.Draft, 404)]
    [InlineData("foreign", EventStatus.Published, 404)]
    [InlineData("foreign", EventStatus.Cancelled, 404)]
    [InlineData("administrator", EventStatus.Draft, 403)]
    [InlineData("dual", EventStatus.Draft, 200)]
    [InlineData("dual", EventStatus.Published, 200)]
    [InlineData("dual", EventStatus.Cancelled, 200)]
    public async Task Roster_RequiresOrganizerAndOwnerOrAdministrator(
        string actor, EventStatus status, int expectedStatus)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        int eventId;
        using (var scope = host.Services.CreateScope())
            eventId = await ArrangeAsync(scope.ServiceProvider, status);
        using var browser = Browser(host);
        if (actor != "anonymous")
        {
            using var login = await LoginAsync(browser, email: ActorEmail(actor));
            Redirect(login);
        }
        var path = $"/Events/Registrations/{eventId}";
        using var response = await browser.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        if (expectedStatus == 302)
        {
            var login = Redirect(response);
            Assert.Equal("/Account/Login", login.AbsolutePath);
            Assert.Equal(path, QueryHelpers.ParseQuery(login.Query)["ReturnUrl"].ToString());
            AssertNoPrivateData(html);
        }
        else if (expectedStatus == 403)
        {
            var denied = Redirect(response);
            Assert.Equal("/Account/AccessDenied", denied.AbsolutePath);
            AssertNoPrivateData(html);
            using var final = await browser.GetAsync(denied);
            Assert.Equal(HttpStatusCode.Forbidden, final.StatusCode);
            var finalHtml = await final.Content.ReadAsStringAsync();
            Assert.Contains("Access denied", finalHtml);
            AssertNoPrivateData(finalHtml);
        }
        else
        {
            Assert.Equal((HttpStatusCode)expectedStatus, response.StatusCode);
            if (expectedStatus == 200)
            {
                Assert.Contains(TargetTitle, html);
                Assert.Contains(TargetName, html);
                Assert.Contains(TargetEmail, html);
                Assert.DoesNotContain(OtherName, html);
                Assert.DoesNotContain(OtherEmail, html);
                Assert.Matches(@"<dt>Current registrations</dt>\s*<dd>1</dd>", html);
                Assert.Matches(@"<dt>Remaining capacity</dt>\s*<dd>9</dd>", html);
            }
            else
            {
                Assert.Contains("Event not found", html, StringComparison.OrdinalIgnoreCase);
                AssertNoPrivateData(html);
            }
        }
        await using var verify = database.CreateContext();
        Assert.Equal(2, await verify.Registrations.CountAsync());
        Assert.Equal(2, await verify.Events.CountAsync());
        var owner = await verify.Users.SingleAsync(user => user.Email == ActorEmail("owner"));
        Assert.Equal(owner.Id, (await verify.Events.SingleAsync(item => item.Id == eventId)).OrganizerId);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("dual")]
    public async Task MissingRoster_Returns404WithoutPrivateData(string actor)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using (var scope = host.Services.CreateScope())
            await ArrangeAsync(scope.ServiceProvider, EventStatus.Draft);
        using var browser = Browser(host);
        using var login = await LoginAsync(browser, email: ActorEmail(actor));
        Redirect(login);
        using var response = await browser.GetAsync("/Events/Registrations/2147483647");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoPrivateData(await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("administrator", false)]
    [InlineData("dual", true)]
    public async Task AdministratorList_RosterLinkMatchesServerPermissions(string actor, bool allowed)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        int eventId;
        using (var scope = host.Services.CreateScope())
            eventId = await ArrangeAsync(scope.ServiceProvider, EventStatus.Draft);
        using var browser = Browser(host);
        using var login = await LoginAsync(browser, email: ActorEmail(actor));
        Redirect(login);
        using var page = await browser.GetAsync("/Admin/Events");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        var links = Regex.Matches(html, @"href=""(/Events/Registrations/\d+)""");
        Assert.Equal(allowed, links.Count > 0);
        if (allowed)
            Assert.Contains(links.Cast<Match>(), match => match.Groups[1].Value == $"/Events/Registrations/{eventId}");
        Assert.DoesNotContain(TargetName, html);
        Assert.DoesNotContain(TargetEmail, html);
        // A direct URL is still protected even when no menu link was rendered.
        using var direct = await browser.GetAsync($"/Events/Registrations/{eventId}");
        if (allowed) Assert.Equal(HttpStatusCode.OK, direct.StatusCode);
        else
        {
            var denied = Redirect(direct);
            using var final = await browser.GetAsync(denied);
            Assert.Equal(HttpStatusCode.Forbidden, final.StatusCode);
            AssertNoPrivateData(await final.Content.ReadAsStringAsync());
        }
    }

    private static string ActorEmail(string actor) => actor + "@example.test";

    private static async Task<int> ArrangeAsync(IServiceProvider services, EventStatus status)
    {
        var owner = await CreateUserAsync(services, ActorEmail("owner"), RoleNames.Organizer);
        var foreign = await CreateUserAsync(services, ActorEmail("foreign"), RoleNames.Organizer);
        await CreateUserAsync(services, ActorEmail("participant"));
        await CreateUserAsync(services, ActorEmail("administrator"), RoleNames.Administrator);
        var dual = await CreateUserAsync(services, ActorEmail("dual"), RoleNames.Organizer);
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.AddToRoleAsync(dual, RoleNames.Administrator)).Succeeded);
        var targetParticipant = await CreateUserAsync(services, TargetEmail);
        targetParticipant.DisplayName = TargetName;
        Assert.True((await users.UpdateAsync(targetParticipant)).Succeeded);
        var otherParticipant = await CreateUserAsync(services, OtherEmail);
        otherParticipant.DisplayName = OtherName;
        Assert.True((await users.UpdateAsync(otherParticipant)).Succeeded);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetLocalNow().DateTime;
        var category = new Category { Name = "F1 Fixture" };
        var target = new Event
        {
            Title = TargetTitle, Description = "Synthetic roster authorization fixture",
            Location = "Fixture", StartDateTime = now.AddDays(5), EndDateTime = now.AddDays(5).AddHours(1),
            Capacity = 10, Status = status, CreatedAt = now, Category = category, OrganizerId = owner.Id
        };
        var other = new Event
        {
            Title = "F1 Other Event", Description = "Unrelated synthetic fixture",
            Location = "Fixture", StartDateTime = now.AddDays(6), EndDateTime = now.AddDays(6).AddHours(1),
            Capacity = 10, Status = EventStatus.Published, CreatedAt = now, Category = category, OrganizerId = foreign.Id
        };
        context.Events.AddRange(target, other);
        context.Registrations.AddRange(
            new Registration { Event = target, UserId = targetParticipant.Id, CreatedAt = now },
            new Registration { Event = other, UserId = otherParticipant.Id, CreatedAt = now });
        await context.SaveChangesAsync();
        return target.Id;
    }

    private static void AssertNoPrivateData(string html)
    {
        foreach (var value in new[] { TargetTitle, TargetName, TargetEmail, OtherName, OtherEmail })
            Assert.DoesNotContain(value, html);
    }
}
