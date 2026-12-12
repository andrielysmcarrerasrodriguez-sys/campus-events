using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using static CampusEvents.Tests.L04TestSupport;

namespace CampusEvents.Tests;

public class ProductionErrorHttpTests
{
    [Theory]
    [InlineData("GET", "/Home/Error")]
    [InlineData("POST", "/Home/Error")]
    [InlineData("GET", "/Home/Index")]
    [InlineData("POST", "/Home/Index")]
    public async Task ProductionError_ReturnsGenericNonCached500ForDirectRouteAndControlledFault(string method, string path)
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = L09TestSupport.ProductionHost(database);
        using var browser = Browser(host);
        Assert.Equal(Environments.Production, host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        using var response = await browser.SendAsync(request);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Something went wrong", html);
        Assert.Contains("We could not complete your request", html);
        Assert.Matches("(?i)<a\\b[^>]*href=\"/Events\"", html);
        foreach (var forbidden in new[] { L09TestSupport.FaultSecret, L09TestSupport.FaultPath,
                     "InvalidOperationException", "Server=fictional-sql", "StackTrace", "Exception Details" })
            Assert.DoesNotContain(forbidden, html, StringComparison.OrdinalIgnoreCase);
    }
}
