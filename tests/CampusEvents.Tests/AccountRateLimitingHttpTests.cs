using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class AccountRateLimitingHttpTests
{
    [Fact]
    public async Task DefaultBudget_AllowsFiveRejectsSixthAndSeparatesRoutesAndResolvedAddresses()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = L09TestSupport.ProductionHost(database);
        using var first = Browser(host);
        first.DefaultRequestHeaders.Add("X-L09-Test-Address", "192.0.2.1");
        for (var i = 0; i < 5; i++)
        {
            using var allowed = await LoginAsync(first, "not-registered@example.test");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            Assert.Contains("Invalid login attempt.", await allowed.Content.ReadAsStringAsync());
        }
        using var refused = await LoginAsync(first, "not-registered@example.test");
        await AssertRefused(refused);
        first.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.99");
        using var spoofed = await LoginAsync(first, "not-registered@example.test");
        await AssertRefused(spoofed);
        using var second = Browser(host);
        second.DefaultRequestHeaders.Add("X-L09-Test-Address", "192.0.2.2");
        using var independent = await LoginAsync(second, "not-registered@example.test");
        Assert.Equal(HttpStatusCode.OK, independent.StatusCode);
        foreach (var path in new[] { "/Account/Login", "/Account/Register", "/Events" })
        {
            using var get = await first.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        }
        using var register = await RegisterAsync(first, "separate-route@example.test");
        Redirect(register);
        await using var verify = database.CreateContext();
        Assert.True(await verify.Users.AnyAsync(u => u.Email == "separate-route@example.test"));
        L09TestSupport.SaveEvidence("account-default-budget", new
        {
            environment = "Production", budget = 5, windowSeconds = 60,
            allowedLoginPosts = 5, refused = 429, spoofedForwardedHeaderRefused = 429,
            independentResolvedAddress = 200, separateRegisterRoute = 302, getsRemainAvailable = true
        });
    }

    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    public async Task AccountBudget_RejectsWithoutMutationThenRecoversAfterShortWindow(string route)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var window = TimeSpan.FromSeconds(3);
        using var host = L09TestSupport.ProductionHost(database, permits: 1, window: window);
        using var browser = Browser(host);
        if (route.EndsWith("Login"))
        {
            using var scope = host.Services.CreateScope();
            await CreateUserAsync(scope.ServiceProvider);
        }
        using var allowed = route.EndsWith("Login")
            ? await LoginAsync(browser) : await RegisterAsync(browser, "first-create@example.test");
        Redirect(allowed);
        using var rejected = route.EndsWith("Login")
            ? await LoginAsync(browser, password: "Fictional-Rejected-Password2!")
            : await RegisterAsync(browser, "rejected-create@example.test");
        await AssertRefused(rejected);
        await using (var verify = database.CreateContext())
        {
            Assert.False(await verify.Users.AnyAsync(u => u.Email == "rejected-create@example.test"));
            Assert.All(await verify.Users.ToListAsync(), user => Assert.Equal(0, user.AccessFailedCount));
            Assert.Equal(1, await verify.Users.CountAsync());
        }
        await Task.Delay(window + TimeSpan.FromMilliseconds(200));
        using var recovered = route.EndsWith("Login")
            ? await LoginAsync(browser) : await RegisterAsync(browser, "rejected-create@example.test");
        Redirect(recovered);
        await using (var verify = database.CreateContext())
            Assert.Equal(route.EndsWith("Login") ? 1 : 2, await verify.Users.CountAsync());
        if (route.EndsWith("Login"))
        {
            using var participant = await browser.GetAsync("/Participant");
            Assert.Equal(HttpStatusCode.OK, participant.StatusCode);
            using var logout = await browser.PostAsync("/Account/Logout", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = await TokenAsync(browser, "/Participant") }));
            Redirect(logout);
            using var afterLogout = await browser.GetAsync("/Participant");
            Assert.Equal("/Account/Login", Redirect(afterLogout).AbsolutePath);
        }
        L09TestSupport.SaveEvidence("account-recovery-" + route.Split('/').Last(), new
        {
            environment = "Production", route, testBudget = 1, testWindowSeconds = 3,
            allowed = 302, refused = 429, recovered = 302, validAntiforgery = true,
            rejectedCreateAbsent = true, inheritedLockoutCounterUnchanged = true
        });
    }

    [Fact]
    public async Task FreshHosts_DoNotShareAccountBudgets()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host1 = L09TestSupport.ProductionHost(database, permits: 1);
        using var host2 = L09TestSupport.ProductionHost(database, permits: 1);
        using var browser1 = Browser(host1);
        using var browser2 = Browser(host2);
        using var first = await LoginAsync(browser1, "unknown@example.test");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var blocked = await LoginAsync(browser1, "unknown@example.test");
        await AssertRefused(blocked);
        using var independent = await LoginAsync(browser2, "unknown@example.test");
        Assert.Equal(HttpStatusCode.OK, independent.StatusCode);
    }

    internal static async Task AssertRefused(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Contains("Too many attempts. Please try again later.", await response.Content.ReadAsStringAsync());
    }
}
