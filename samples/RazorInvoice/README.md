# A PDF invoice and packing slip from Razor

Tide Kiln is a fictional ceramics studio. One order powers two print templates. MVC downloads the invoice as a named attachment. A Minimal API returns a packing slip inline, without the prices.

## Run

Use the .NET 10 SDK on Windows x64, glibc Linux x64 or macOS x64 or Arm64. Choose one starting point.

- **From a clone**, open a terminal in `samples/RazorInvoice`. The sample builds the adapter from the source in this repository.
- **From the [standalone ZIP](https://github.com/fullbleed-engine/fullbleed-dotnet/releases/download/aspnet-v0.1.0/razor-invoice.zip)**, extract the entire archive and open a terminal in `RazorInvoice`. Keep the local `Packages` folder and `NuGet.Config` with the project. This copy uses the bundled unsigned adapter.

Both paths restore `FullBleed.DotNet 0.2.11` from NuGet.org. In the folder containing `RazorInvoice.csproj`, start the server.

```sh
dotnet run -c Release --no-launch-profile -- --urls http://127.0.0.1:5080
```

- [Download the invoice](http://127.0.0.1:5080/invoice.pdf) for USD 790.00.
- [Open the packing slip](http://127.0.0.1:5080/packing-slip.pdf) for 25 pieces.

## Make a change

In `Program.cs`, change the quantity of breakfast bowls from 8 to 10. Stop the server with Ctrl+C and run it again. The total increases to USD 854.00 and the slip should show 27 pieces. Prices stay off the slip.

| File | What to change |
| --- | --- |
| `Program.cs` | Order data, endpoint names, PDF title, fonts and the SVG asset |
| `Views/Orders/Invoice.cshtml` | MVC invoice with view data and prices |
| `PackingSlip.razor` | Component with an `Order` parameter and packing checkboxes |
| `print.css` | Print size, margins, colors and typography shared by both documents |
| `kiln.svg` | The studio mark |

The source checkout shares fonts with the showcase project. The standalone ZIP includes them in `Fonts` alongside their licenses. Choose files that cover your languages, select them in CSS and check the resulting PDFs.

## Using real records

The two sample URLs serve synthetic data without authentication. Add authorization and an account-scoped order lookup before serving customer data. Keep the templates, asset paths and stylesheet under application control. Razor escapes the displayed fields. Avoid raw HTML for customer input.

The sample allows one active render at a time. If a request gets HTTP 503, honor `Retry-After` before retrying. An HTTP 500 can indicate a template error, renderer error or reported missing glyph. See the [ASP.NET Core guide](https://docs.fullbleed.dev/guides/aspnet-pdf/) for limits and the API.
