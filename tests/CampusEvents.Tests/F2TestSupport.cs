using System.Globalization;
using System.Net;
using System.Text.Json;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

internal static class F2TestSupport
{
    internal sealed class Scenario : IAsyncDisposable
    {
        internal IsolatedSqlServerDatabase Database { get; }
        internal WebApplicationFactory<Program> Host { get; }
        internal Dictionary<string, string> Users { get; } = new();
        internal DateTime Now { get; private set; }
        internal int EventId { get; private set; }
        internal int CategoryId { get; private set; }

        private Scenario(IsolatedSqlServerDatabase database, WebApplicationFactory<Program> host)
        { Database = database; Host = host; }

        internal static async Task<Scenario> CreateAsync(DbCommandInterceptor? interceptor = null)
        {
            var database = await IsolatedSqlServerDatabase.CreateAsync();
            RecordDatabase("created", database.ConnectionString);
            var host = CreateHost(database);
            if (interceptor is not null)
                host = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                    services.RemoveAll<ApplicationDbContext>();
                    services.AddDbContext<ApplicationDbContext>(options =>
                        options.UseSqlServer(database.ConnectionString).AddInterceptors(interceptor));
                }));
            var scenario = new Scenario(database, host);
            try
            {
                using var scope = host.Services.CreateScope();
                foreach (var (actor, role) in new[]
                {
                    ("owner", RoleNames.Organizer), ("foreign", RoleNames.Organizer),
                    ("student", (string?)null), ("other", (string?)null),
                    ("admin", RoleNames.Administrator), ("dual", RoleNames.Organizer)
                })
                    scenario.Users[actor] = (await CreateUserAsync(scope.ServiceProvider, Mail(actor), role)).Id;
                var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var dual = await manager.FindByIdAsync(scenario.Users["dual"]);
                Assert.True((await manager.AddToRoleAsync(dual!, RoleNames.Administrator)).Succeeded);
                scenario.Now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetLocalNow().DateTime;
                await using var context = database.CreateContext();
                var category = new Category { Name = "F2 Category" };
                var item = new Event
                {
                    Title = "F2 Main Event", Description = "Synthetic test event", Location = "Fixture",
                    StartDateTime = scenario.Now.AddDays(5), EndDateTime = scenario.Now.AddDays(5).AddHours(1),
                    Capacity = 2, Status = EventStatus.Published, CreatedAt = scenario.Now.AddDays(-1),
                    OrganizerId = scenario.Users["owner"], Category = category
                };
                context.Events.Add(item);
                await context.SaveChangesAsync();
                scenario.EventId = item.Id;
                scenario.CategoryId = category.Id;
                return scenario;
            }
            catch { host.Dispose(); await database.DisposeAsync(); RecordDatabase("disposed",database.ConnectionString); throw; }
        }

        internal static string Mail(string actor) => "f2-" + actor + "@example.test";

        internal async Task<HttpClient> BrowserAsync(string actor = "student")
        {
            var client = Browser(Host);
            if (actor != "anonymous")
            {
                using var login = await LoginAsync(client, Mail(actor));
                Redirect(login);
            }
            return client;
        }

        internal async Task<HttpResponseMessage> PostAsync(HttpClient browser, string path,
            Dictionary<string,string>? fields = null, bool token = true)
        {
            var values = fields is null ? new Dictionary<string,string>() : new(fields);
            if (token) values["__RequestVerificationToken"] = await TokenAsync(browser, "/Account/Login");
            return await browser.PostAsync(path, new FormUrlEncodedContent(values));
        }

        internal Dictionary<string,string> EventForm(string title = "F2 Edited Event", int capacity = 2) => new()
        {
            ["Title"] = title, ["Description"] = "Synthetic editable content", ["Location"] = "Fixture",
            ["CategoryId"] = CategoryId.ToString(), ["Capacity"] = capacity.ToString(),
            ["StartDateTime"] = Now.AddDays(5).ToString("s", CultureInfo.InvariantCulture),
            ["EndDateTime"] = Now.AddDays(5).AddHours(1).ToString("s", CultureInfo.InvariantCulture)
        };

        internal async Task SetEventAsync(EventStatus status, int startOffsetSeconds = 432000, int capacity = 2)
        {
            await using var context = Database.CreateContext();
            var item = await context.Events.SingleAsync(e => e.Id == EventId);
            item.Status = status; item.StartDateTime = Now.AddSeconds(startOffsetSeconds);
            item.EndDateTime = item.StartDateTime.AddHours(1); item.Capacity = capacity;
            await context.SaveChangesAsync();
        }

        internal async Task<int> AddRegistrationAsync(string actor = "student", int? eventId = null)
        {
            await using var context = Database.CreateContext();
            var registration = new Registration
            { EventId = eventId ?? EventId, UserId = Users[actor], CreatedAt = Now.AddHours(-1) };
            context.Registrations.Add(registration); await context.SaveChangesAsync();
            return registration.Id;
        }

        internal async Task SeedEventCountAsync(int count)
        {
            await using var context = Database.CreateContext();
            if (count == 0) context.Events.Remove(await context.Events.SingleAsync());
            for (var i=1; i<count; i++)
                context.Events.Add(new Event
                {
                    Title = $"F2 Event {i:D3}", Description = "Synthetic page fixture", Location = "Fixture",
                    CategoryId = CategoryId, OrganizerId = Users[i % 2 == 0 ? "owner" : "foreign"],
                    StartDateTime = Now.AddDays(5), EndDateTime = Now.AddDays(5).AddHours(1),
                    CreatedAt = Now, Capacity = 2, Status = (EventStatus)(i % 3)
                });
            await context.SaveChangesAsync();
        }

        internal async Task<string> SnapshotAsync()
        {
            await using var context = Database.CreateContext();
            return JsonSerializer.Serialize(new
            {
                Events = await context.Events.AsNoTracking().OrderBy(e=>e.Id).Select(e=>new
                { e.Id,e.Title,e.Description,e.Location,e.CategoryId,e.OrganizerId,e.Status,e.Capacity,e.StartDateTime,e.EndDateTime,e.CreatedAt }).ToListAsync(),
                Registrations = await context.Registrations.AsNoTracking().OrderBy(r=>r.Id)
                    .Select(r=>new{r.Id,r.UserId,r.EventId,r.CreatedAt}).ToListAsync(),
                Categories = await context.Categories.AsNoTracking().OrderBy(c=>c.Id).Select(c=>new{c.Id,c.Name}).ToListAsync(),
                Roles = await context.UserRoles.AsNoTracking().OrderBy(r=>r.UserId).ThenBy(r=>r.RoleId)
                    .Select(r=>new{r.UserId,r.RoleId}).ToListAsync()
            });
        }

        public async ValueTask DisposeAsync() { Host.Dispose(); await Database.DisposeAsync(); RecordDatabase("disposed",Database.ConnectionString); }
    }


    private static readonly object JournalLock = new();

    private static void RecordDatabase(string kind,string connection)
    {
        var directory=Environment.GetEnvironmentVariable("CEMS_F2_EVIDENCE_DIRECTORY");
        if(directory is null) return;
        if(!Directory.Exists(directory)) throw new DirectoryNotFoundException("F2 evidence directory is missing.");
        var name=new SqlConnectionStringBuilder(connection).InitialCatalog;
        if(!name.StartsWith("CemsL02Test_",StringComparison.Ordinal))
            throw new InvalidOperationException("Only fixture-owned database names may enter the test journal.");
        var line=JsonSerializer.Serialize(new {kind,database=name,run=Environment.GetEnvironmentVariable("CEMS_F2_RUN_LABEL"),at=DateTimeOffset.UtcNow});
        lock(JournalLock) File.AppendAllText(Path.Combine(directory,"f2-sql-lifecycle.jsonl"),line+Environment.NewLine);
    }

    internal static async Task<string> FollowAsync(HttpClient browser, HttpResponseMessage response)
    {
        var location = Redirect(response);
        using var page = await browser.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        return await page.Content.ReadAsStringAsync();
    }

    internal static async Task AssertDeniedAsync(HttpClient browser, HttpResponseMessage response, bool anonymous)
    {
        var target = Redirect(response);
        Assert.Equal(anonymous ? "/Account/Login" : "/Account/AccessDenied", target.AbsolutePath);
        if (!anonymous)
        {
            using var final = await browser.GetAsync(target);
            Assert.Equal(HttpStatusCode.Forbidden, final.StatusCode);
        }
    }
}
