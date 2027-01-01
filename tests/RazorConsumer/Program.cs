using FullBleed.AspNetCore;
using FullBleed.DotNet;
using Microsoft.AspNetCore.Mvc;
using RazorConsumer;

var builder = WebApplication.CreateBuilder(args);
var componentsOnly = builder.Configuration["components-only"] == "yes";
if (!componentsOnly) builder.Services.AddControllersWithViews();
builder.Services.AddSingleton<BarrierState>();
builder.Services.AddScoped<ScopeMarker>();
builder.Services.AddFullBleedPdf();
builder.Services.AddFullBleedPdf(maxConcurrentRenders: 2); // The first registration wins.

Reject<ArgumentException>(() => new ViewResult { StatusCode = 403 }.ToPdf());
Reject<ArgumentOutOfRangeException>(() => builder.Services.AddFullBleedPdf(0));
foreach (var name in new[] { "", "../bad.pdf", "dir\\bad.pdf", "a\r\nx: bad" })
{
    Reject<ArgumentException>(() => RazorPdf.Component<Proof>(fileDownloadName: name));
}

var app = builder.Build();
if (!componentsOnly) app.MapControllers();
app.MapGet("/component", (ScopeMarker marker) =>
{
    marker.Value = "scope-visible";
    return RazorPdf.Component<Proof>(new Dictionary<string, object?> { [nameof(Proof.Value)] = "<b>text</b> & A" },
        "@page { size: 6in 4in; margin: 12pt; }", "résumé.pdf");
});
app.MapGet("/hold", () => Make("hold"));
app.MapGet("/entered", async (BarrierState gate) =>
{
    await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
    return Results.Ok();
});
app.MapGet("/release", (BarrierState gate) => gate.Resume.TrySetResult());
app.MapGet("/throw", () => Make("throw"));
app.MapGet("/missing", () => RazorPdf.Component<Proof>(
    new Dictionary<string, object?> { [nameof(Proof.Value)] = "unsupported 日" },
    css: "body, p { font-family: Inter; }",
    options: new FullBleedEngineOptions
    {
        Assets = [FullBleedAsset.FromPath(Path.Combine(AppContext.BaseDirectory, "Inter-Variable.ttf"), FullBleedAssetKind.Font)]
    }));
app.MapGet("/cancel", async (HttpContext http) =>
{
    var previous = http.RequestAborted;
    using var abort = CancellationTokenSource.CreateLinkedTokenSource(previous);
    http.RequestAborted = abort.Token;
    try
    {
        await RazorPdf.Component<Proof>(new Dictionary<string, object?> { [nameof(Proof.Abort)] = abort })
            .ExecuteAsync(http);
        return Results.Problem();
    }
    catch (OperationCanceledException) when (abort.IsCancellationRequested)
    {
        return Results.NoContent();
    }
    finally
    {
        http.RequestAborted = previous;
    }
});
app.Run();

static RazorPdfResult Make(string text) =>
    RazorPdf.Component<Proof>(new Dictionary<string, object?> { [nameof(Proof.Value)] = text });

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected validation failure.");
}

public sealed class BarrierState
{
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class ScopeMarker
{
    public string Value { get; set; } = "fresh-scope";
}

public sealed class PrintController : Controller
{
    [HttpGet("/view")]
    public IActionResult PagePdf()
    {
        ViewData["stamp"] = "view-data";
        TempData["id"] = "temporary";
        return View("Receipt", model: "<i>model</i> & B").ToPdf("@page { size: 5in 5in; margin: 20pt; }");
    }

    [HttpGet("/bad-view")]
    public IActionResult Bad() => View("private-missing-path").ToPdf();

    [HttpGet("/mvc-component")]
    public IActionResult ComponentPdf() => RazorPdf.Component<Proof>();
}
