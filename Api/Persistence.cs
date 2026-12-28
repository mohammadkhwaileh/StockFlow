using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using static Access;

partial class Store
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Balance> Balances => Set<Balance>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    partial void Configure(ModelBuilder m)
    {
        m.Entity<Product>().HasIndex(p => p.Sku).IsUnique();
        m.Entity<Balance>().HasKey(p => new { p.WarehouseId, p.ProductId });
        m.Entity<Balance>().HasOne<Product>().WithMany().HasForeignKey(p => p.ProductId);
        m.Entity<Balance>().HasOne<Warehouse>().WithMany().HasForeignKey(p => p.WarehouseId);
        m.Entity<Invoice>().HasOne<Product>().WithMany().HasForeignKey(p => p.ProductId);
        m.Entity<Invoice>().HasOne<Warehouse>().WithMany().HasForeignKey(p => p.WarehouseId);
        m.Entity<Invoice>().HasOne<Contact>().WithMany().HasForeignKey(p => p.ContactId);
        m.Entity<Payment>().HasOne<Invoice>().WithMany().HasForeignKey(p => p.InvoiceId);
    }
}

