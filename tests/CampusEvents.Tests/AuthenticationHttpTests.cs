using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class AuthenticationHttpTests
{
    [Fact]
    public async Task AnonymousParticipant_RedirectsToLoginWithLocalReturnUrl()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using var browser = Browser(host);
        using var response = await browser.GetAsync("/Participant");
        var target = Redirect(response);
        Assert.Equal("/Account/Login", target.AbsolutePath);
        Assert.Equal("/Participant", QueryHelpers.ParseQuery(target.Query)["ReturnUrl"].ToString());
        using var deniedPage = await browser.GetAsync("/Account/AccessDenied");
        Assert.Equal("/Account/Login", Redirect(deniedPage).AbsolutePath);
    }

    [Fact]
    public async Task Registration_ConfirmsCreationWithoutSigningInOrGrantingRoles()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using var browser = Browser(host);
        using var registration = await RegisterAsync(browser);
        var target = Redirect(registration);
        Assert.StartsWith("/Events", target.AbsolutePath);
        Assert.DoesNotContain(".AspNetCore.Identity.Application", string.Join(";", registration.Headers.GetValues("Set-Cookie")));
        using var catalog = await browser.GetAsync(target);
        Assert.Contains("Account created. Sign in to continue.", await catalog.Content.ReadAsStringAsync());
        using var protectedPage = await browser.GetAsync("/Participant");
        Assert.Equal("/Account/Login", Redirect(protectedPage).AbsolutePath);
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = Assert.Single(await users.Users.ToListAsync());
        Assert.NotNull(user.PasswordHash);
        Assert.NotEqual(Password, user.PasswordHash);
        Assert.Empty(await users.GetRolesAsync(user));
    }

    [Fact]
    public async Task DuplicateEmail_RejectsSecondAccountIgnoringCase()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using var browser = Browser(host);
        using var first = await RegisterAsync(browser);
        Redirect(first);
        using var second = await RegisterAsync(browser, email: Email.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Contains("already taken", await second.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Users.CountAsync());
    }

    [Theory]
    [InlineData("", "valid@example.test", Password, Password)]
    [InlineData("Student", "not-an-email", Password, Password)]
    [InlineData("Student", "valid@example.test", "short", "short")]
    [InlineData("Student", "valid@example.test", Password, "Different-Password2!")]
    public async Task InvalidRegistration_PreservesSafeInputAndCreatesNoUser(string name, string email, string password, string confirmation)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using var browser = Browser(host);
        using var result = await RegisterAsync(browser, email, name, password, confirmation);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var html = await result.Content.ReadAsStringAsync();
        Assert.Contains("validation", html);
        Assert.Contains(WebUtility.HtmlEncode(email), html);
        Assert.DoesNotContain("value=\"" + password + "\"", html);
        await using var verify = database.CreateContext();
        Assert.Equal(0, await verify.Users.CountAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(RoleNames.Organizer)]
    [InlineData(RoleNames.Administrator)]
    public async Task RealLoginCookie_AllRolesReachParticipantAndSeeOwnEncodedIdentity(string? role)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using (var setup = host.Services.CreateScope())
            await CreateUserAsync(setup.ServiceProvider, role: role);
        using var browser = Browser(host);
        using var login = await LoginAsync(browser);
        Assert.Equal("/Participant", Redirect(login).AbsolutePath);
        Assert.Contains(".AspNetCore.Identity.Application", string.Join(";", login.Headers.GetValues("Set-Cookie")));
        using var page = await browser.GetAsync("/Participant");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("Signed in as", html);
        Assert.Contains("<strong>" + WebUtility.HtmlEncode(Email) + "</strong>", html);
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(Email);
        Assert.NotNull(user);
        Assert.DoesNotContain("Participant", await users.GetRolesAsync(user));
    }

    [Fact]
    public async Task UnknownEmailAndWrongPassword_ShowSameGenericMessageAndRemainAnonymous()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using (var setup = host.Services.CreateScope()) await CreateUserAsync(setup.ServiceProvider);
        using var browser = Browser(host);
        foreach (var email in new[] { "unknown@example.test", Email })
        {
            using var response = await LoginAsync(browser, email, "Wrong-FixturePassword2!");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Invalid login attempt.", await response.Content.ReadAsStringAsync());
            using var protectedPage = await browser.GetAsync("/Participant");
            Assert.Equal("/Account/Login", Redirect(protectedPage).AbsolutePath);
        }
    }

    [Theory]
    [InlineData("https://external.example/path")]
    [InlineData("//external.example/path")]
    public async Task ExternalReturnUrl_FallsBackToLocalCatalog(string returnUrl)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using (var setup = host.Services.CreateScope()) await CreateUserAsync(setup.ServiceProvider);
        using var browser = Browser(host);
        using var response = await LoginAsync(browser, returnUrl: returnUrl);
        Assert.StartsWith("/Events", Redirect(response).AbsolutePath);
    }

    [Fact]
    public async Task Logout_RejectsGetAndMissingTokenThenEndsSessionOnValidPost()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using (var setup = host.Services.CreateScope()) await CreateUserAsync(setup.ServiceProvider);
        using var browser = Browser(host);
        using var login = await LoginAsync(browser);
        Redirect(login);
        using var get = await browser.GetAsync("/Account/Logout");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
        using var missing = await browser.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var stillSignedIn = await browser.GetAsync("/Participant");
        Assert.Equal(HttpStatusCode.OK, stillSignedIn.StatusCode);
        using var logout = await browser.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["__RequestVerificationToken"] = await TokenAsync(browser, "/Participant") }));
        Redirect(logout);
        using var after = await browser.GetAsync("/Participant");
        Assert.Equal("/Account/Login", Redirect(after).AbsolutePath);
    }

    [Theory]
    [InlineData("/Account/Register")]
    [InlineData("/Account/Login")]
    public async Task AccountPost_WithoutAntiforgeryIsRejectedWithoutCreatingUser(string path)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using var browser = Browser(host);
        using var response = await browser.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        { ["Email"] = Email, ["Password"] = Password, ["ConfirmPassword"] = Password, ["DisplayName"] = "Student" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var verify = database.CreateContext();
        Assert.Equal(0, await verify.Users.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrganizerBoundary_UsesRealRoleAndFinalAccessible403(bool organizer)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using (var setup = host.Services.CreateScope())
            await CreateUserAsync(setup.ServiceProvider, role: organizer ? RoleNames.Organizer : null);
        using var browser = Browser(host);
        using var login = await LoginAsync(browser);
        Redirect(login);
        using var response = await browser.GetAsync("/Events/Manage");
        if (organizer) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        else
        {
            var denied = Redirect(response);
            Assert.Equal("/Account/AccessDenied", denied.AbsolutePath);
            using var page = await browser.GetAsync(denied);
            Assert.Equal(HttpStatusCode.Forbidden, page.StatusCode);
            var html = await page.Content.ReadAsStringAsync();
            Assert.Contains("<h1>Access denied</h1>", html);
            Assert.Contains("does not have permission", html);
            Assert.Matches("(?i)<a\\b[^>]*href=\"/Events\"", html);
        }
    }

    [Theory]
    [InlineData("/Account/Register", "DisplayName", "Email", "Password", "ConfirmPassword")]
    [InlineData("/Account/Login", "Email", "Password")]
    public async Task AccountForms_RenderAssociatedLabelsAndAntiforgery(string path, params string[] fields)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = CreateHost(database);
        using var browser = Browser(host);
        using var page = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        foreach (var field in fields)
        {
            Assert.Matches("(?i)<label\\b[^>]*for=\"" + Regex.Escape(field) + "\"", html);
            Assert.Matches("(?i)<input\\b[^>]*id=\"" + Regex.Escape(field) + "\"", html);
        }
        Assert.Contains("__RequestVerificationToken", html);
    }
}
