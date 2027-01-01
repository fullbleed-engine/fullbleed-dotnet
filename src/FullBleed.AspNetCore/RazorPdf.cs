using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using FullBleed.DotNet;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FullBleed.AspNetCore;

/// <summary>Render application-owned Razor templates to PDF with Fullbleed.</summary>
public static class RazorPdf
{
    /// <summary>
    /// Register a shared, non-queueing limit for this service provider. Excess requests receive 503.
    /// For MVC views also call AddControllersWithViews.
    /// </summary>
    public static IServiceCollection AddFullBleedPdf(this IServiceCollection services, int maxConcurrentRenders = 1)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrentRenders);
        services.TryAddSingleton(_ => new RenderGate(maxConcurrentRenders));
        return services;
    }

    /// <summary>
    /// Print a server-rendered component with the supplied parameters and static CSS.
    /// Omit fileDownloadName for an inline response. Use trusted engine options and templates.
    /// </summary>
    public static RazorPdfResult Component<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TComponent>(
        IDictionary<string, object?>? parameters = null,
        string css = "",
        string? fileDownloadName = null,
        FullBleedEngineOptions? options = null)
        where TComponent : IComponent
    {
        var values = parameters is null ? ParameterView.Empty : ParameterView.FromDictionary(parameters);
        return new RazorPdfResult(async (http, _) =>
        {
            var services = http.RequestServices;
            await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
            return await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var component = await renderer.RenderComponentAsync<TComponent>(values);
                return component.ToHtmlString();
            });
        }, css, fileDownloadName, options);
    }

    /// <summary>
    /// Print a controller's View result using MVC view discovery, view data, layout and partials.
    /// Omit fileDownloadName for an inline response. Pass print CSS explicitly.
    /// </summary>
    public static RazorPdfResult ToPdf(
        this ViewResult view,
        string css = "",
        string? fileDownloadName = null,
        FullBleedEngineOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.StatusCode is not (null or 200))
        {
            throw new ArgumentException("Only successful MVC views can be returned as a PDF.", nameof(view));
        }

        return new RazorPdfResult((_, action) => RenderViewAsync(view, action ??
            throw new InvalidOperationException("Return View(...).ToPdf() from an MVC action.")),
            css, fileDownloadName, options);
    }

    private static async Task<string> RenderViewAsync(ViewResult result, ActionContext action)
    {
        var http = action.HttpContext;
        var services = http.RequestServices;
        var executor = services.GetRequiredService<IActionResultExecutor<ViewResult>>() as ViewResultExecutor
            ?? throw new InvalidOperationException("PDF views require the MVC ViewResultExecutor.");
        var match = executor.FindView(action, result);
        match.EnsureSuccessful(null);
        var view = match.View;
        try
        {
            var data = result.ViewData ?? new ViewDataDictionary(
                services.GetRequiredService<IModelMetadataProvider>(), action.ModelState);
            var temp = result.TempData ?? services.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(http);
            var htmlOptions = services.GetRequiredService<IOptions<MvcViewOptions>>().Value.HtmlHelperOptions;
            using var writer = new StringWriter(CultureInfo.CurrentCulture);
            var context = new ViewContext(action, view, data, temp, writer, htmlOptions);
            await view.RenderAsync(context);
            return writer.ToString();
        }
        finally
        {
            (view as IDisposable)?.Dispose();
        }
    }
}
