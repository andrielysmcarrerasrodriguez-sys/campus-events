using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace CampusEvents.Tests;

internal static class L04TestSupport
{
    // Disposable test credentials only; never classroom or production secrets.
    internal const string Password = "FixtureOnly-Password1!";
    internal const string Email = "student@example.test";

    internal static WebApplicationFactory<Program> CreateHost(IsolatedSqlServerDatabase database, bool isolateAccountBudget = true)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CampusEvents.csproj")))
            directory = directory.Parent;
        var root = directory?.FullName ?? throw new DirectoryNotFoundException("Cannot locate the internal web project.");
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("L04UtcMinus4", TimeSpan.FromHours(-4), "CEMS", "CEMS"));
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseContentRoot(root);
            builder.UseSetting("ConnectionStrings:DefaultConnection", database.ConnectionString);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = database.ConnectionString }));
            builder.ConfigureTestServices(services =>
            {
                // Existing business tests keep their own scope; dedicated L09 HTTP tests exercise the real budgets.
                if (isolateAccountBudget)
                    services.Configure<AccountPostRateLimitOptions>(options => options.PermitLimit = 1000);
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<ApplicationDbContext>();
                services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(database.ConnectionString));
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            });
        });
    }

    internal static IHost CreateSeedHost(IsolatedSqlServerDatabase database, string environment = "Development")
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environment });
        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(database.ConnectionString));
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireNonAlphanumeric = false;
        }).AddEntityFrameworkStores<ApplicationDbContext>();
        return builder.Build();
    }

    internal static Dictionary<string, string?> SeedSettings() => new()
    {
        ["SeedAccounts:Administrator:Email"] = "admin@example.test",
        ["SeedAccounts:Administrator:Password"] = Password,
        ["SeedAccounts:Organizer:Email"] = "organizer@example.test",
        ["SeedAccounts:Organizer:Password"] = "FixtureOnly-Organizer2!"
    };

    internal static IConfiguration SeedConfiguration(Dictionary<string, string?>? values = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(values ?? SeedSettings()).Build();

    internal static HttpClient Browser(WebApplicationFactory<Program> host) => host.CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true, BaseAddress = new Uri("https://localhost") });

    internal static async Task<ApplicationUser> CreateUserAsync(IServiceProvider services, string email = Email,
        string? role = null, string? id = null)
    {
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, DisplayName = "L04 Student" };
        if (id is not null) user.Id = id;
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        if (role is not null)
        {
            var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roles.RoleExistsAsync(role)) Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        }
        return user;
    }

    internal static async Task<string> TokenAsync(HttpClient browser, string path)
    {
        using var page = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        foreach (Match input in Regex.Matches(html, @"<input\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var name = Regex.Match(input.Value, "\\bname\\s*=\\s*[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
            if (name.Groups[1].Value != "__RequestVerificationToken") continue;
            var value = Regex.Match(input.Value, "\\bvalue\\s*=\\s*[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
            Assert.True(value.Success);
            return WebUtility.HtmlDecode(value.Groups[1].Value);
        }
        throw new InvalidOperationException("Rendered form has no antiforgery token.");
    }

    internal static Uri Redirect(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = Assert.IsType<Uri>(response.Headers.Location);
        var target = location.IsAbsoluteUri ? location : new Uri(new Uri("https://localhost"), location);
        Assert.Equal("localhost", target.Host);
        Assert.Equal("https", target.Scheme);
        return target;
    }

    internal static async Task<HttpResponseMessage> LoginAsync(HttpClient browser, string email = Email,
        string password = Password, string returnUrl = "/Participant") => await browser.PostAsync("/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email, ["Password"] = password, ["ReturnUrl"] = returnUrl,
                ["__RequestVerificationToken"] = await TokenAsync(browser, "/Account/Login")
            }));

    internal static async Task<HttpResponseMessage> RegisterAsync(HttpClient browser, string email = Email,
        string name = "L04 Student", string password = Password, string confirmation = Password) =>
        await browser.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email, ["DisplayName"] = name, ["Password"] = password, ["ConfirmPassword"] = confirmation,
            ["Role"] = "Administrator", ["IsAdministrator"] = "true",
            ["__RequestVerificationToken"] = await TokenAsync(browser, "/Account/Register")
        }));
}
