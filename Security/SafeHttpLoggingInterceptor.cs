using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CampusEvents.Security;

// Route values and unmatched URL segments are untrusted: log the MVC route shape instead.
public sealed class SafeHttpLoggingInterceptor : IHttpLoggingInterceptor
{
    private static readonly object IncludePath = new();
    private static readonly object OriginalRoute = new();

    public static void CaptureRoute(HttpContext context)
    {
        // ExceptionHandler re-executes /Home/Error on this same context; retain the original route shape.
        if (context.Items.ContainsKey(OriginalRoute)) return;
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        var path = action is null ? "/[unmatched-or-static]" : $"/{action.ControllerName}/{action.ActionName}";
        if (action is not null && context.Request.RouteValues.TryGetValue("id", out var id) && id is not null)
            path += "/{id}";
        context.Items[OriginalRoute] = path;
    }

    public ValueTask OnRequestAsync(HttpLoggingInterceptorContext context)
    {
        if (context.TryDisable(HttpLoggingFields.RequestPath))
            context.HttpContext.Items[IncludePath] = true;
        return ValueTask.CompletedTask;
    }

    public ValueTask OnResponseAsync(HttpLoggingInterceptorContext context)
    {
        if (context.HttpContext.Items.ContainsKey(IncludePath))
        {
            var path = context.HttpContext.Items.TryGetValue(OriginalRoute, out var original)
                ? original : "/[unmatched-or-static]";
            context.AddParameter("Path", path);
        }
        return ValueTask.CompletedTask;
    }
}
