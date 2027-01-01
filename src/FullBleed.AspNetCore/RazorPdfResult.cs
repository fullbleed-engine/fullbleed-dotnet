using FullBleed.DotNet;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FullBleed.AspNetCore;

internal sealed class RenderGate(int capacity) : IDisposable
{
    internal SemaphoreSlim Slots { get; } = new(capacity, capacity);

    public void Dispose() => Slots.Dispose();
}

/// <summary>An MVC action result and Minimal API result that writes a private PDF response.</summary>
public sealed class RazorPdfResult : ActionResult, IResult
{
    private readonly Func<HttpContext, ActionContext?, Task<string>> _render;
    private readonly string _css;
    private readonly string? _filename;
    private readonly FullBleedEngineOptions? _options;

    internal RazorPdfResult(Func<HttpContext, ActionContext?, Task<string>> render,
        string css, string? filename, FullBleedEngineOptions? options)
    {
        if (filename is not null && (string.IsNullOrWhiteSpace(filename) ||
            filename.Any(c => c is '/' or '\\' || char.IsControl(c))))
        {
            throw new ArgumentException("Supply a file name without a path or control characters.", nameof(filename));
        }

        _render = render;
        _css = css ?? throw new ArgumentNullException(nameof(css));
        _filename = filename;
        _options = options;
    }

    /// <inheritdoc/>
    public override Task ExecuteResultAsync(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return WriteAsync(context.HttpContext, context);
    }

    /// <inheritdoc/>
    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        return WriteAsync(httpContext, null);
    }

    private async Task WriteAsync(HttpContext http, ActionContext? action)
    {
        var token = http.RequestAborted;
        token.ThrowIfCancellationRequested();
        var gate = http.RequestServices.GetService<RenderGate>() ??
            throw new InvalidOperationException("Register services.AddFullBleedPdf() before returning a PDF.");
        var headers = http.Response.Headers;
        headers.CacheControl = "private, no-store";
        headers.XContentTypeOptions = "nosniff";

        if (!gate.Slots.Wait(0, token))
        {
            headers.RetryAfter = "2";
            await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "PDF renderer is busy.").ExecuteAsync(http);
            return;
        }

        var phase = "template";
        byte[] pdf;
        try
        {
            var html = await _render(http, action);
            token.ThrowIfCancellationRequested();
            phase = "renderer";
            using var engine = new FullBleedEngine(_options);
            var result = engine.RenderPdfWithDiagnostics(html, _css);
            if (result.Diagnostics.MissingGlyphs.Count != 0)
            {
                phase = "font coverage";
                throw new InvalidOperationException("The configured fonts do not cover the document.");
            }

            pdf = result.Pdf;
        }
        catch (Exception error) when (!token.IsCancellationRequested && !http.Response.HasStarted)
        {
            // Template exceptions can contain model values and local paths.
            http.RequestServices.GetRequiredService<ILogger<RazorPdfResult>>()
                .LogError("PDF generation failed during {Phase} ({ErrorType}).", phase, error.GetType().Name);
            await Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
                title: "The PDF could not be generated.").ExecuteAsync(http);
            return;
        }
        finally
        {
            gate.Slots.Release();
        }

        token.ThrowIfCancellationRequested();
        await TypedResults.File(pdf, "application/pdf", _filename).ExecuteAsync(http);
    }
}
