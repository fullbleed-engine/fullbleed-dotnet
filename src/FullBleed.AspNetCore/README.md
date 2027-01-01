# Fullbleed for ASP.NET Core

Return an MVC view or a Blazor component as a PDF. Razor renders the template on the server. [FullBleed.DotNet](https://www.nuget.org/packages/FullBleed.DotNet/0.2.11) turns that static HTML and your print CSS into PDF bytes in the same process.

[Download the invoice and packing slip project](https://github.com/fullbleed-engine/fullbleed-dotnet/releases/download/aspnet-v0.1.0/razor-invoice.zip) · [See the source](https://github.com/fullbleed-engine/fullbleed-dotnet/tree/aspnet-v0.1.0/samples/RazorInvoice)

## Install

For a new project, extract the [runnable sample](https://github.com/fullbleed-engine/fullbleed-dotnet/releases/download/aspnet-v0.1.0/razor-invoice.zip). It includes the unsigned adapter package and restores the base library from NuGet.org. For a clone of this repository, [run the sample from source](../../samples/RazorInvoice). Both use the .NET 10 SDK on Windows x64, glibc Linux x64 or macOS x64 or Arm64.

For an existing .NET 10 web app with implicit usings enabled, extract [the adapter source and license](https://github.com/fullbleed-engine/fullbleed-dotnet/releases/download/aspnet-v0.1.0/razor-adapter-source.zip) next to your `.csproj`. Keep the `FullBleed.AspNetCore` folder intact. Add the base library in that directory.

```sh
dotnet add package FullBleed.DotNet --version 0.2.11
```

Use either the source files or the compiled adapter in a project. [Check the download hashes](https://github.com/fullbleed-engine/fullbleed-dotnet/releases/download/aspnet-v0.1.0/SHA256SUMS) and [follow a complete example](https://docs.fullbleed.dev/guides/aspnet-pdf/).

## MVC view

Import `FullBleed.AspNetCore` in Program.cs and your controller. Before `builder.Build()` register the services.

```csharp
builder.Services.AddControllersWithViews();
builder.Services.AddFullBleedPdf();
```

In a controller action, pass the same model you use in the Razor view. MVC resolves the view, its layout and partials. For print, choose a layout without site navigation. Pass static print CSS directly.

```csharp
return View("Invoice", order).ToPdf(
    css: "@page { size: A4; margin: 18mm; } h1 { color: #174f56; }",
    fileDownloadName: "invoice.pdf");
```

## Razor component

For a Minimal API, `AddFullBleedPdf()` is enough for a component with no additional services. This example uses a `Receipt.razor` component with a string parameter named `Number`. Import its namespace and `FullBleed.AspNetCore`.

```csharp
app.MapGet("/receipt.pdf", () => RazorPdf.Component<Receipt>(
    new Dictionary<string, object?> { [nameof(Receipt.Number)] = "A100" },
    css: "h1 { color: #174f56; }"));
```

The component runs in the request scope. Rendering awaits asynchronous lifecycle work. JavaScript, browser layout and interactive events do not run. Include required styles explicitly, including any scoped CSS. For images and fonts pass registered assets via `options: new FullBleedEngineOptions { ... }` from `FullBleed.DotNet`. See [the sample's font setup](https://github.com/fullbleed-engine/fullbleed-dotnet/blob/aspnet-v0.1.0/samples/RazorInvoice/Program.cs).

## HTTP and operational behavior

- Omit `fileDownloadName` for inline display. Supply a plain filename for an attachment. Responses are private and marked `no-store`.
- Only render templates, asset paths and CSS controlled by the application. Keep Razor escaping enabled for user fields. Authenticate requests, authorize access to each record and bound document sizes before rendering.
- The default is one active render per service provider. `AddFullBleedPdf(maxConcurrentRenders: 2)` changes that limit. A busy renderer returns HTTP 503 with `Retry-After`. Profile your own memory and CPU before increasing the limit.
- Rendering buffers the HTML and PDF. Aborting a request can stop work between phases. It cannot interrupt an active native render. Use separate processes for hard timeouts.
- A failed template, failed render or reported missing glyph returns a generic HTTP 500 before PDF output starts. The adapter logs the phase and exception type. Standard PDF fonts can substitute characters without reporting a missing glyph. Register fonts that cover your languages, select them with `font-family` in the CSS and inspect the output.
