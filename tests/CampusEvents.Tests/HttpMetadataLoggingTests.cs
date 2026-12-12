using System.Net;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class HttpMetadataLoggingTests
{
    [Fact]
    public async Task ProductionHttpLogs_CaptureGet429500WithoutPasswordsCookiesTokensQueriesOrRoster()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var logs = new L09TestSupport.HttpLogSink();
        using var host = L09TestSupport.ProductionHost(database, permits: 1, logs: logs);
        using var browser = Browser(host);
        const string rosterName = "FictionalL09PrivateRosterName";
        const string rosterEmail = "private-l09-roster@example.test";
        const string querySecret = "FictionalL09PrivateQuery";
        const string cookieSecret = "FictionalL09PrivateCookie";
        const string headerSecret = "FictionalL09PrivateHeader";
        string ownerId, studentId;
        using (var scope = host.Services.CreateScope())
        {
            ownerId = (await CreateUserAsync(scope.ServiceProvider, role: RoleNames.Organizer)).Id;
            var student = await CreateUserAsync(scope.ServiceProvider, rosterEmail);
            student.DisplayName = rosterName;
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            Assert.True((await users.UpdateAsync(student)).Succeeded);
            studentId = student.Id;
        }
        int eventId;
        await using (var context = database.CreateContext())
        {
            var item = new Event
            {
                Title = "L09 Fictional Event", Description = "Disposable test data", Location = "Fixture",
                StartDateTime = new DateTime(2030, 1, 1), EndDateTime = new DateTime(2030, 1, 1, 1, 0, 0),
                Status = EventStatus.Published, Capacity = 5, CreatedAt = new DateTime(2026, 4, 15),
                OrganizerId = ownerId, Category = new Category { Name = "L09 Fictional Category" }
            };
            context.Events.Add(item);
            await context.SaveChangesAsync();
            context.Registrations.Add(new Registration { EventId = item.Id, UserId = studentId, CreatedAt = new DateTime(2026, 4, 15) });
            await context.SaveChangesAsync();
            eventId = item.Id;
        }
        using var get = await browser.GetAsync("/Events?search=" + querySecret);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var token = await TokenAsync(browser, "/Account/Login");
        using var login = await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = Email, ["Password"] = Password, ["ReturnUrl"] = "/Participant", ["__RequestVerificationToken"] = token
        }));
        Redirect(login);
        var authenticationCookie = login.Headers.GetValues("Set-Cookie")
            .First(value => value.StartsWith(".AspNetCore.Identity.Application=")).Split(';')[0].Split('=', 2)[1];
        using var roster = await browser.GetAsync($"/Events/Registrations/{eventId}");
        Assert.Equal(HttpStatusCode.OK, roster.StatusCode);
        var rosterHtml = await roster.Content.ReadAsStringAsync();
        Assert.Contains(rosterName, rosterHtml);
        Assert.Contains(rosterEmail, rosterHtml);
        var freshToken = await TokenAsync(browser, "/Account/Login");
        using var blockedRequest = new HttpRequestMessage(HttpMethod.Post, "/Account/Login?private=" + querySecret);
        blockedRequest.Headers.Add("Cookie", "L09Fictional=" + cookieSecret);
        blockedRequest.Headers.Add("X-L09-Private", headerSecret);
        blockedRequest.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = Email, ["Password"] = Password, ["__RequestVerificationToken"] = freshToken
        });
        using var blocked = await browser.SendAsync(blockedRequest);
        await AccountRateLimitingHttpTests.AssertRefused(blocked);
        using var fault = await browser.GetAsync("/Home/Index?private=" + querySecret);
        Assert.Equal(HttpStatusCode.InternalServerError, fault.StatusCode);

        var entries = logs.Entries.ToArray();
        Assert.NotEmpty(entries);
        AssertEntry(entries, "GET", "/Events/Index", 200);
        AssertEntry(entries, "POST", "/Account/Login", 429);
        AssertEntry(entries, "GET", "/Home/Index", 500);
        AssertEntry(entries, "GET", "/Events/Registrations/{id}", 200);
        var output = string.Join("\n", entries.Select(e => e.Message));
        foreach (var secret in new[] { Password, token, freshToken, authenticationCookie, cookieSecret, headerSecret,
                     querySecret, rosterName, rosterEmail, database.ConnectionString,
                     L09TestSupport.FaultSecret, L09TestSupport.FaultPath })
            Assert.DoesNotContain(secret, output, StringComparison.Ordinal);
        foreach (var field in new[] { "RequestBody:", "ResponseBody:", "Cookie:", "Authorization:", "QueryString:" })
            Assert.DoesNotContain(field, output, StringComparison.OrdinalIgnoreCase);
        var configured = host.Services.GetRequiredService<IOptions<HttpLoggingOptions>>().Value;
        Assert.Equal(HttpLoggingFields.RequestMethod | HttpLoggingFields.RequestPath |
            HttpLoggingFields.ResponseStatusCode | HttpLoggingFields.Duration, configured.LoggingFields);
        Assert.True(configured.CombineLogs);
        L09TestSupport.SaveEvidence("http-metadata-proof", new
        {
            environment = "Production", category = L09TestSupport.HttpLogSink.Category,
            fieldAllowlist = new[] { "Method", "Path (canonical MVC route; values redacted)", "StatusCode", "Duration" },
            observedStatuses = new[] { 200, 429, 500 }, logEntries = entries,
            redactionChecks = "PASS: password, cookies, antiforgery, query, header, SQL connection, fault details and real synthetic roster absent",
            localSink = "restricted test ILoggerProvider; evidence outside Git", productionSinkAndRetention = "PENDING operator approval"
        });
    }

    [Fact]
    public async Task ProductionHttpLogs_RedactUntrustedRouteValuesAndUnmatchedPaths()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var logs = new L09TestSupport.HttpLogSink();
        using var host = L09TestSupport.ProductionHost(database, logs: logs);
        using var browser = Browser(host);
        const string privateSegment = "FictionalL09PrivateRouteSegment";
        using var known = await browser.GetAsync("/Home/Index/" + privateSegment);
        Assert.Equal(HttpStatusCode.InternalServerError, known.StatusCode);
        using var unmatched = await browser.GetAsync("/not-a-controller/" + privateSegment);
        Assert.Equal(HttpStatusCode.NotFound, unmatched.StatusCode);
        var entries = logs.Entries.ToArray();
        AssertEntry(entries, "GET", "/Home/Index/{id}", 500);
        AssertEntry(entries, "GET", "/[unmatched-or-static]", 404);
        Assert.DoesNotContain(privateSegment, string.Join("\n", entries.Select(e => e.Message)));
        L09TestSupport.SaveEvidence("http-path-redaction", new { environment = "Production", sensitiveRouteSegmentAbsent = true, entries });
    }

    private static void AssertEntry(L09TestSupport.HttpEntry[] entries, string method, string path, int status)
    {
        var matches = entries.Where(e => e.Message.Contains("Method: " + method, StringComparison.Ordinal) &&
            e.Message.Contains("Path: " + path, StringComparison.Ordinal) &&
            e.Message.Contains("StatusCode: " + status, StringComparison.Ordinal)).ToArray();
        Assert.True(matches.Length == 1, $"Expected one {method} {path} {status} entry. Captured:\n" +
            string.Join("\n", entries.Select(e => e.Message)));
        var entry = Assert.Single(matches);
        Assert.Contains("Duration:", entry.Message);
    }
}
