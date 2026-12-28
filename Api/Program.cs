using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Security.Cryptography;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Identity;
using System.Text;
using MediatR;

var b = WebApplication.CreateBuilder(args);
var cfg = b.Configuration;
var dbName = "Portfolio_StockFlow_Studio";
b.Services.AddDbContext<Store>(o => o.UseSqlServer(cfg.GetConnectionString("Default") ??
    $@"Server=(localdb)\MSSQLLocalDB;Database={dbName};Integrated Security=true;TrustServerCertificate=true"));
var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
b.Services.AddSingleton(key);
b.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new()
    {
        ValidIssuer = dbName,
        ValidAudience = dbName,
        IssuerSigningKey = key,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(5)
    };
    o.Events = new()
    {
        OnMessageReceived = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/events")) ctx.Token = ctx.Request.Query["access_token"];
            return Task.CompletedTask;
        },
        OnTokenValidated = async ctx =>
        {
            var uid = ctx.Principal!.Id();
            if (!await ctx.HttpContext.RequestServices.GetRequiredService<Store>().Accounts.AnyAsync(u => u.Id == uid && u.Active && u.Role == ctx.Principal!.Role())) ctx.Fail("Account unavailable");
        }
    };
});
b.Services.AddAuthorization();
b.Services.AddMediatR(x => x.RegisterServicesFromAssemblyContaining<Store>());
b.Services.AddSignalR();
b.Services.AddMemoryCache();
b.Services.AddHttpClient();
b.Services.AddEndpointsApiExplorer();
b.Services.AddSwaggerGen();
b.Services.AddHostedService<ClockService>();
var app = b.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Store>();
    await db.Database.MigrateAsync();
    if (!await db.Accounts.AnyAsync())
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var a in Domain.People) db.Accounts.Add(Access.New(a.login, a.name, a.role, "Portfolio!26"));
        await db.SaveChangesAsync();
        await Domain.Seed(db);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
app.Use(async (c, next) =>
{
    try
    {
        if (c.Request.Path.StartsWithSegments("/api"))
        {
            c.Response.Headers.CacheControl = "no-store";
            if (c.Request.Method != "GET" && c.Request.Headers["X-Portfolio"] != "demo")
            {
                c.Response.StatusCode = 403; return;
            }
        }
        await next();
    }
    catch (Rule r) { c.Response.StatusCode = 409; await c.Response.WriteAsJsonAsync(new { error = r.Message }); }
    catch (DbUpdateException e) { app.Logger.LogWarning(e, "Conflict"); c.Response.StatusCode = 409; await c.Response.WriteAsJsonAsync(new { error = "Check duplicate or linked records." }); }
});
app.UseDefaultFiles(); app.UseStaticFiles(); app.UseSwagger(); app.UseSwaggerUI();
app.UseAuthentication(); app.UseAuthorization();
app.MapHub<Events>("/events").RequireAuthorization();
app.MapPost("/api/login", async (Login dto, Store db, HttpContext ctx) =>
{
    var u = await db.Accounts.SingleOrDefaultAsync(x => x.Login == dto.LoginName && x.Active);
    if (u == null || string.IsNullOrEmpty(dto.Password) || new PasswordHasher<Account>().VerifyHashedPassword(u, u.Hash, dto.Password) == PasswordVerificationResult.Failed)
        return Results.Unauthorized();
    return await Issue(u, db, ctx);
});
const string cookie = "StockFlow_refresh";
app.MapPost("/api/refresh", async (HttpContext ctx, Store db) =>
{
    if (!ctx.Request.Cookies.TryGetValue(cookie, out var token)) return Results.Unauthorized();
    var hash = Access.Digest(token);
    var u = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Refresh == hash && x.Expires > DateTime.UtcNow && x.Active);
    if (u == null || await db.Accounts.Where(x => x.Id == u.Id && x.Refresh == hash).ExecuteUpdateAsync(s => s.SetProperty(x => x.Refresh, (string?)null)) != 1) return Results.Unauthorized();
    db.Attach(u);
    return await Issue(u, db, ctx);
});
app.MapPost("/api/logout", async (HttpContext ctx, Store db) =>
{
    if (ctx.Request.Cookies.TryGetValue(cookie, out var t))
    {
        var hash = Access.Digest(t);
        await db.Accounts.Where(x => x.Refresh == hash).ExecuteUpdateAsync(s => s.SetProperty(x => x.Refresh, (string?)null));
    }
    ctx.Response.Cookies.Delete(cookie, new CookieOptions { Path = "/api" }); return Results.NoContent();
});
async Task<IResult> Issue(Account u, Store db, HttpContext ctx)
{
    var token = new JwtSecurityToken(dbName, dbName, [new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()), new Claim(ClaimTypes.Role, u.Role), new Claim(ClaimTypes.Name, u.Name)], expires: DateTime.UtcNow.AddMinutes(20), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    var r = Convert.ToHexString(RandomNumberGenerator.GetBytes(48));
    u.Refresh = Access.Digest(r); u.Expires = DateTime.UtcNow.AddDays(1);
    await db.SaveChangesAsync();
    ctx.Response.Cookies.Append(cookie, r, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = ctx.Request.IsHttps, Path = "/api", Expires = u.Expires });
    return Results.Ok(new { token = new JwtSecurityTokenHandler().WriteToken(token), u.Id, u.Name, u.Role });
}
var api = app.MapGroup("/api").RequireAuthorization();
api.MapGet("/workspace", async (ClaimsPrincipal user, ISender mediator) => await mediator.Send(new Dashboard(user)));
api.MapPost("/commands", async (Command dto, ClaimsPrincipal user, ISender mediator, IHubContext<Events> hub) =>
{
    var id = await mediator.Send(new Execute(dto, user));
    await hub.Clients.All.SendAsync("updated");
    return Results.Ok(new { id });
});
Domain.Routes(app, api);
app.Run();

class Events : Hub { }
record Login(string LoginName, string Password);
class Rule(string message) : Exception(message);
static class Access
{
    public static int Id(this ClaimsPrincipal u) => int.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static string Role(this ClaimsPrincipal u) => u.FindFirstValue(ClaimTypes.Role)!;
    public static string Digest(string t) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(t)));
    public static Account New(string login, string name, string role, string password)
    {
        var a = new Account { Login = login.Trim().ToLowerInvariant(), Name = name.Trim(), Role = role };
        a.Hash = new PasswordHasher<Account>().HashPassword(a, password); return a;
    }
    public static void Require(bool ok, string message = "Action unavailable for this account.") { if (!ok) throw new Rule(message); }
}
class Account
{
    public int Id { get; set; }
    public string Login { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public bool Active { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore] public string Hash { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public string? Refresh { get; set; }
    public DateTime Expires { get; set; }
}
class Audit
{
    public int Id { get; set; }
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public int Reference { get; set; }
    public DateTime Created { get; set; } = DateTime.UtcNow;
}
partial class Store(DbContextOptions<Store> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Audit> Audit => Set<Audit>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<Account>().HasIndex(x => x.Login).IsUnique(); Configure(m);
    }
    partial void Configure(ModelBuilder m);
}
record Dashboard(ClaimsPrincipal User) : IRequest<object>;
record Execute(Command Input, ClaimsPrincipal User) : IRequest<int>;
class Queries(Store db, Microsoft.Extensions.Caching.Memory.IMemoryCache cache) : IRequestHandler<Dashboard, object>
{
    public Task<object> Handle(Dashboard q, CancellationToken ct) => Domain.Read(db, q.User, cache);
}
class Commands(Store db) : IRequestHandler<Execute, int>
{
    public async Task<int> Handle(Execute cmd, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serialize demo writes per database. Concurrent readers are unaffected.
        await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r = sp_getapplock @Resource='StockFlow', @LockMode='Exclusive', @LockTimeout=7500; IF @r<0 THROW 51000,'Busy',1;", ct);
        var id = await Domain.Change(db, cmd.Input, cmd.User);
        db.Audit.Add(new() { Actor = cmd.User.Identity!.Name!, Action = cmd.Input.Action, Reference = id });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return id;
    }
}
class ClockService(IServiceScopeFactory scopes, ILogger<ClockService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stop))
        {
            try { using var scope = scopes.CreateScope(); await Domain.Tick(scope.ServiceProvider); }
            catch (Exception ex) { log.LogWarning(ex, "Background job deferred"); }
        }
    }
}


