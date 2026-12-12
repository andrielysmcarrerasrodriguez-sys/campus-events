using CampusEvents.Controllers;
using CampusEvents.Security;
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CampusEvents.Tests;

internal static class L09TestSupport
{
    internal const string FaultSecret = "L09-Fictional-Sql-Password-DoNotDisclose";
    internal const string FaultPath = @"C:\fictional-private\CemsFault.cs";

    internal static WebApplicationFactory<Program> ProductionHost(IsolatedSqlServerDatabase database,
        int? permits = null, TimeSpan? window = null, HttpLogSink? logs = null) =>
        L04TestSupport.CreateHost(database, isolateAccountBudget: false).WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Production);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Logging:LogLevel:" + HttpLogSink.Category] = "Information" }));
            builder.ConfigureTestServices(services =>
            {
                services.Configure<MvcOptions>(options => options.Filters.Add(new ControlledFaultFilter()));
                services.AddSingleton<IStartupFilter>(new TestAddressFilter());
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(TimeProvider.System);
                if (permits is not null || window is not null)
                    services.Configure<AccountPostRateLimitOptions>(options =>
                    {
                        if (permits is not null) options.PermitLimit = permits.Value;
                        if (window is not null) options.Window = window.Value;
                    });
                if (logs is not null) services.AddSingleton<ILoggerProvider>(logs);
            });
        });

    // Simulates resolved socket addresses only in this isolated host; production never trusts this header.
    private sealed class TestAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextRequest) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-L09-Test-Address"], out var address))
                    context.Connection.RemoteIpAddress = address;
                await nextRequest(context);
            });
            next(app);
        };
    }

    internal sealed class HttpLogSink : ILoggerProvider
    {
        internal const string Category = "Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware";
        internal ConcurrentQueue<HttpEntry> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this, categoryName);
        public void Dispose() { }
        private sealed class CaptureLogger(HttpLogSink sink, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => category == Category && level >= LogLevel.Information;
            public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(level)) return;
                var fields = state as IEnumerable<KeyValuePair<string, object?>>;
                sink.Entries.Enqueue(new HttpEntry(formatter(state, exception),
                    fields?.Where(p => p.Key != "{OriginalFormat}").ToDictionary(p => p.Key, p => p.Value?.ToString() ?? "")
                    ?? new Dictionary<string, string>()));
            }
        }
    }

    internal sealed record HttpEntry(string Message, Dictionary<string, string> Fields);

    internal static void SaveEvidence(string name, object evidence)
    {
        var directory = Environment.GetEnvironmentVariable("CEMS_L09_EVIDENCE_DIRECTORY");
        if (directory is null) return;
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("L09 evidence directory is missing.");
        var stage = Environment.GetEnvironmentVariable("CEMS_F2_RUN_LABEL") ?? "standalone";
        File.WriteAllText(Path.Combine(directory, stage + "-" + name + ".json"),
            JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
    }

    // Registered exclusively by the test host. No fault endpoint or switch ships with CEMS.
    private sealed class ControlledFaultFilter : IAsyncActionFilter
    {
        public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.Controller is HomeController && context.ActionDescriptor.RouteValues["action"] == "Index")
                throw new InvalidOperationException($"Controlled test fault; Server=fictional-sql;Password={FaultSecret}; {FaultPath}");
            return next();
        }
    }
}
