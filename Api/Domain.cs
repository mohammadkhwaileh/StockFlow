using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using static Access;

record Command(string Action, int Id = 0, int ProductId = 0, int WarehouseId = 0, int ContactId = 0, int Destination = 0,
    int Units = 0, int Paid = 0, string Name = "", string Detail = "", string Kind = "", int Cost = 0, int Price = 0, int Minimum = 5, string Password = "");
static class Domain
{
    public static (string login, string name, string role)[] People => [("admin", "Mohammad K", "Admin"), ("sales", "Lina Ali", "Sales"), ("ops", "Omar A", "Operations")];
    public static void Routes(WebApplication app, RouteGroupBuilder api) { }
    public static Task Tick(IServiceProvider services) => Task.CompletedTask;
    public static async Task Seed(Store db)
    {
        var products = new[] { "Studio headphones", "Nova keyboard", "Orbit speaker", "Atlas monitor", "Pulse mouse", "Arc lamp", "Wave earbuds", "Dock station", "Slate tablet", "Beam camera", "Core charger", "Air microphone" };
        int[] prices = [149, 99, 79, 279, 49, 65, 129, 85, 349, 95, 45, 120];
        for (int i = 0; i < products.Length; i++) db.Products.Add(new() { Name = products[i], Sku = $"SF-{101 + i}", Price = prices[i], Cost = prices[i] * 3 / 5, Minimum = i == 2 ? 75 : 18, Category = new[] { "Audio", "Accessories", "Audio", "Displays", "Accessories", "Lighting" }[i % 6] });
        foreach (var city in new[] { "Amman", "Irbid", "Aqaba" }) db.Warehouses.Add(new() { Name = city + " Hub", Branch = city });
        foreach (var name in new[] { "Noura Studio", "Frame Labs", "Urban Loft", "Helio Group", "Linea Supply", "Axis Trading" })
            db.Contacts.Add(new() { Name = name, Kind = name.Contains("Supply") || name.Contains("Trading") ? "Supplier" : "Customer" });
        await db.SaveChangesAsync();
        var rng = new Random(19);
        var list = await db.Products.OrderBy(p => p.Id).ToListAsync();
        var bins = new List<Balance>();
        foreach (var w in await db.Warehouses.ToListAsync()) foreach (var p in list)
        {
            bins.Add(new() { WarehouseId = w.Id, ProductId = p.Id, Units = rng.Next(34, 130) });
        }
        db.Balances.AddRange(bins);
        for (int day = 29; day >= 0; day--) for (int j = 0; j < 6; j++)
        {
            var bin = bins[rng.Next(bins.Count)]; var p = list.Single(x => x.Id == bin.ProductId);
            var buy = j == 0; var units = buy ? rng.Next(6, 18) : rng.Next(1, 6);
            if (!buy && bin.Units < units) continue;
            bin.Units += buy ? units : -units;
            var total = units * (buy ? p.Cost : p.Price);
            db.Invoices.Add(new()
            {
                Kind = buy ? "Purchase" : "Sale",
                ProductId = p.Id,
                WarehouseId = bin.WarehouseId,
                Units = units,
                Total = total,
                Paid = day < 3 && j == 2 ? 0 : total,
                ContactId = buy ? rng.Next(5, 7) : rng.Next(1, 5),
                Created = DateTime.UtcNow.AddDays(-day).AddMinutes(j - 6),
                Profit = buy ? 0 : (p.Price - p.Cost) * units
            });
        }
        await db.SaveChangesAsync();
        foreach (var v in await db.Invoices.Where(x => x.Paid > 0).ToListAsync()) db.Payments.Add(new() { InvoiceId = v.Id, Amount = v.Paid, Created = v.Created });
        db.Audit.Add(new() { Actor = "System", Action = "Opening balances & demo orders" });
    }
    public static async Task<object> Read(Store db, ClaimsPrincipal u, IMemoryCache cache) => new
    {
        products = await db.Products.OrderBy(x => x.Id).ToListAsync(),
        warehouses = await db.Warehouses.OrderBy(x => x.Id).ToListAsync(),
        contacts = await db.Contacts.ToListAsync(),
        balances = await db.Balances.ToListAsync(),
        invoices = await db.Invoices.OrderByDescending(x => x.Id).ToListAsync(),
        payments = await db.Payments.OrderByDescending(x => x.Id).ToListAsync(),
        audit = u.Role() == "Admin" ? await db.Audit.OrderByDescending(x => x.Id).Take(200).ToListAsync() : [],
        users = u.Role() == "Admin" ? await db.Accounts.ToListAsync() : []
    };
    public static async Task<int> Change(Store db, Command c, ClaimsPrincipal user)
    {
        bool admin = user.Role() == "Admin", ops = admin || user.Role() == "Operations", sales = admin || user.Role() == "Sales";
        var name = c.Name?.Trim() ?? "";
        if (c.Action is "Product" or "Warehouse" or "Contact" or "User")
        {
            Require(name.Length is > 1 and <= 80 && !string.IsNullOrWhiteSpace(c.Detail) && c.Detail.Length <= 80, "Check the name and details.");
        }
        switch (c.Action)
        {
            case "User":
                {
                    Require(admin && c.Kind is "Sales" or "Operations" && c.Password.Length >= 10);
                    var a = New(c.Detail, name, c.Kind, c.Password); db.Accounts.Add(a); await db.SaveChangesAsync(); return a.Id;
                }
            case "Toggle":
                {
                    var a = await db.Accounts.FindAsync(c.Id) ?? throw new Rule("Account not found.");
                    Require(admin && a.Role != "Admin"); a.Active = !a.Active; a.Refresh = null; return a.Id;
                }
            case "Product":
                {
                    Require(ops && c.Price is > 0 and <= 100000 && c.Cost is > 0 and <= 100000 && c.Minimum is >= 0 and <= 100000 && !string.IsNullOrWhiteSpace(c.Kind), "Check SKU, prices and permissions.");
                    var p = c.Id == 0 ? new Product() : await db.Products.FindAsync(c.Id) ?? throw new Rule("Unknown product.");
                    p.Name = name; p.Sku = c.Detail.Trim().ToUpperInvariant(); p.Category = c.Kind.Trim(); p.Price = c.Price; p.Cost = c.Cost; p.Minimum = c.Minimum;
                    if (c.Id == 0)
                    {
                        db.Products.Add(p); await db.SaveChangesAsync();
                        foreach (var w in await db.Warehouses.ToListAsync()) db.Balances.Add(new() { ProductId = p.Id, WarehouseId = w.Id });
                    }
                    return p.Id;
                }
            case "Warehouse":
                {
                    Require(admin); var w = new Warehouse { Name = name, Branch = c.Detail }; db.Warehouses.Add(w); await db.SaveChangesAsync();
                    foreach (var p in await db.Products.ToListAsync()) db.Balances.Add(new() { ProductId = p.Id, WarehouseId = w.Id }); return w.Id;
                }
            case "Contact":
                {
                    Require(c.Kind == "Customer" ? sales : ops && c.Kind == "Supplier");
                    var a = new Contact { Name = name, Kind = c.Kind, Phone = c.Detail }; db.Contacts.Add(a); await db.SaveChangesAsync(); return a.Id;
                }
            case "Pay":
                {
                    var original = await db.Invoices.FindAsync(c.Id) ?? throw new Rule("Unknown invoice.");
                    Require(original.Kind == "Sale" ? sales : ops);
                    Require(c.Paid > 0 && c.Paid <= original.Total - original.Paid, "Payment exceeds outstanding balance.");
                    original.Paid += c.Paid; db.Payments.Add(new() { InvoiceId = c.Id, Amount = c.Paid }); return c.Id;
                }
        }
        var sale = c.Action == "Sale"; var transfer = c.Action == "Transfer"; var ret = c.Action == "Return";
        Require((sale && sales) || (c.Action == "Purchase" && ops) || (transfer && ops) || ret);
        var pId = c.ProductId; var wId = c.WarehouseId; var contact = c.ContactId;
        int sign = sale || transfer ? -1 : 1, total = 0, profit = 0;
        Require(c.Units is > 0 and <= 10000, "Quantity must be between 1 and 10000.");
        if (ret)
        {
            var src = await db.Invoices.FindAsync(c.Id) ?? throw new Rule("Unknown invoice.");
            Require(src.Kind == "Sale" ? sales : ops && src.Kind == "Purchase");
            Require(src.Total == src.Paid, "Settle the invoice before returning goods.");
            int returned = await db.Invoices.Where(x => x.Original == src.Id).SumAsync(x => x.Units);

            pId = src.ProductId; wId = src.WarehouseId; contact = src.ContactId!.Value;
            sign = src.Kind == "Sale" ? 1 : -1; total = StockRules.Refund(src.Total, src.Units, returned, c.Units); profit = -(src.Profit / src.Units) * c.Units;
        }
        else if (!transfer)
        {
            Require(await db.Contacts.AnyAsync(x => x.Id == contact && x.Kind == (sale ? "Customer" : "Supplier")), "Select a valid contact.");
            var p = await db.Products.FindAsync(pId) ?? throw new Rule("Unknown product.");
            total = (sale ? p.Price : p.Cost) * c.Units; profit = sale ? (p.Price - p.Cost) * c.Units : 0;
            Require(c.Paid >= 0 && c.Paid <= total, "Check the payment amount.");
        }
        var balance = await db.Balances.FindAsync(wId, pId) ?? throw new Rule("Unknown location.");
        balance.Units = StockRules.Adjust(balance.Units, sign * c.Units);
        if (transfer)
        {
            Require(wId != c.Destination, "Choose a different hub.");
            var dest = await db.Balances.FindAsync(c.Destination, pId) ?? throw new Rule("Unknown destination.");
            dest.Units = checked(dest.Units + c.Units);
        }
        var bill = new Invoice
        {
            Kind = c.Action,
            WarehouseId = wId,
            ProductId = pId,
            Units = c.Units,
            ContactId = transfer ? null : contact,
            Destination = transfer ? c.Destination : null,
            Total = total,
            Profit = profit,
            Paid = ret ? total : transfer ? 0 : c.Paid,
            Original = ret ? c.Id : null
        };
        db.Invoices.Add(bill); await db.SaveChangesAsync();
        if (bill.Paid != 0) db.Payments.Add(new() { InvoiceId = bill.Id, Amount = bill.Paid });
        return bill.Id;
    }
}

