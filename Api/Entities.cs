using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using static Access;

class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Category { get; set; } = "";
    public int Cost { get; set; }
    public int Price { get; set; }
    public int Minimum { get; set; }
}
class Warehouse
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Branch { get; set; } = "";
}
class Balance
{
    public int ProductId { get; set; }
    public int WarehouseId { get; set; }
    public int Units { get; set; }
}
class Contact
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Phone { get; set; } = "";
}
class Invoice
{
    public int Id { get; set; }
    public int WarehouseId { get; set; }
    public int? Destination { get; set; }
    public int ProductId { get; set; }
    public int? ContactId { get; set; }
    public string Kind { get; set; } = "";
    public int? Original { get; set; }
    public int Units { get; set; }
    public int Total { get; set; }
    public int Paid { get; set; }
    public int Profit { get; set; }
    public DateTime Created { get; set; } = DateTime.UtcNow;
}
class Payment
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public int Amount { get; set; }
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

