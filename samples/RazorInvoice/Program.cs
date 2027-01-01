using FullBleed.AspNetCore;
using FullBleed.DotNet;
using Microsoft.AspNetCore.Mvc;
using RazorInvoice;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddFullBleedPdf();

// One fictional order. Authorize and load the record per request in a real app.
builder.Services.AddSingleton(new Order("TK-2048", "Lucía & Co.", "14 Linden Way", "Portland, OR 97205",
[
    new("BK-08", "Breakfast bowl", "Juniper", 8, 32m),
    new("MC-04", "Mug", "Sea salt", 12, 24m),
    new("PL-02", "Serving plate", "Ochre", 3, 58m),
    new("CR-12", "Creamer", "Juniper", 2, 36m)
]));
builder.Services.AddSingleton(new PrintTheme(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "print.css"))));

var app = builder.Build();
app.MapControllers();
app.MapGet("/", () => Results.Redirect("/invoice.pdf"));
app.MapGet("/packing-slip.pdf", (Order order, PrintTheme theme) =>
    RazorPdf.Component<PackingSlip>(
        new Dictionary<string, object?> { [nameof(PackingSlip.Order)] = order },
        css: theme.Css, options: theme.Options($"Packing slip {order.Number}")));
app.Run();

public sealed class OrdersController(Order order, PrintTheme theme) : Controller
{
    [HttpGet("/invoice.pdf")]
    public IActionResult Invoice()
    {
        ViewData["Due"] = "15 Jun 2027";
        return View(order).ToPdf(css: theme.Css,
            fileDownloadName: $"invoice-{order.Number}.pdf",
            options: theme.Options($"Invoice {order.Number}"));
    }
}

public sealed record PrintTheme(string Css)
{
    public FullBleedEngineOptions Options(string title) => new()
    {
        DocumentLanguage = "en-US",
        DocumentTitle = title,
        Assets = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fonts"), "*.ttf")
            .Order(StringComparer.Ordinal)
            .Select(path => FullBleedAsset.FromPath(path, FullBleedAssetKind.Font))
            .Append(FullBleedAsset.FromPath(Path.Combine(AppContext.BaseDirectory, "kiln.svg"),
                FullBleedAssetKind.Svg, "kiln.svg"))
            .ToList()
    };
}

public sealed record Item(string Code, string Name, string Glaze, int Quantity, decimal Price)
{
    public decimal Total => Quantity * Price;
}

public sealed record Order(string Number, string Customer, string Street, string City, IReadOnlyList<Item> Items)
{
    public decimal Total => Items.Sum(item => item.Total);
    public static string Money(decimal amount) => amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}
