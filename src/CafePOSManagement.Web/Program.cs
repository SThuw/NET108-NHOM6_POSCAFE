using System.Globalization;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
using CafePOSManagement.Web.Services.Implementations;
using CafePOSManagement.Web.Services.Interfaces;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using CafePOSManagement.Web.DAL;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using CafePOSManagement.Web.Services;

var builder = WebApplication.CreateBuilder(args);

var vietnameseCulture = (CultureInfo)CultureInfo.GetCultureInfo("vi-VN").Clone();
vietnameseCulture.NumberFormat.CurrencySymbol = "₫";
vietnameseCulture.NumberFormat.CurrencyDecimalDigits = 0;
CultureInfo.DefaultThreadCurrentCulture = vietnameseCulture;
CultureInfo.DefaultThreadCurrentUICulture = vietnameseCulture;

builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(vietnameseCulture);
    options.SupportedCultures = [vietnameseCulture];
    options.SupportedUICultures = [vietnameseCulture];
    // Một ngôn ngữ ở giai đoạn này, không đổi theo ngôn ngữ của trình duyệt.
    options.RequestCultureProviders.Clear();
});

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.ModelBindingMessageProvider.SetAttemptedValueIsInvalidAccessor((_, field) => $"Giá trị nhập cho {field} không hợp lệ.");
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/Login/Login";
    options.AccessDeniedPath = "/Login/Denied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Events.OnValidatePrincipal = async context =>
    {
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var account = string.IsNullOrWhiteSpace(id) ? null : UserDAL.GetById(id);
        var expectedRole = account?.Role == true ? "Manager" : "Employee";
        if (account?.Active == true && context.Principal!.IsInRole(expectedRole)) return;
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("EmployeeOrManager", policy => policy.RequireRole("Employee", "Manager"));
    options.AddPolicy("ManagerOnly", policy => policy.RequireRole("Manager"));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("PasswordReset", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

var resolvedConnectionString = ResolveWorkingConnectionString(builder.Configuration.GetConnectionString("CafePos"));
CafePOSManagement.Web.Utils.DBUtil.connString = resolvedConnectionString;

builder.Services.AddDbContext<CafePosDbContext>(options =>
{
    options.UseSqlServer(resolvedConnectionString, sql => sql.EnableRetryOnFailure());
});

static string ResolveWorkingConnectionString(string? configured)
{
    // Nếu cấu hình đã chỉ định tài khoản SQL Server từ xa (VD: Hosting/VPS Somee), dùng trực tiếp luôn
    if (!string.IsNullOrWhiteSpace(configured) &&
        (configured.Contains("user id=", StringComparison.OrdinalIgnoreCase) ||
         configured.Contains("uid=", StringComparison.OrdinalIgnoreCase)))
    {
        return configured;
    }

    var candidates = new List<string>();
    if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured);
    candidates.Add("Server=(localdb)\\MSSQLLocalDB;Database=CafePOS;Integrated Security=True;TrustServerCertificate=True;");
    candidates.Add("Server=.;Database=CafePOS;Integrated Security=True;TrustServerCertificate=True;");
    candidates.Add("Server=.\\SQLEXPRESS;Database=CafePOS;Integrated Security=True;TrustServerCertificate=True;");
    candidates.Add("Server=localhost\\SQLEXPRESS;Database=CafePOS;Integrated Security=True;TrustServerCertificate=True;");

    foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
    {
        try
        {
            var csb = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(candidate)
            {
                InitialCatalog = "master",
                ConnectTimeout = 2
            };
            using var conn = new Microsoft.Data.SqlClient.SqlConnection(csb.ConnectionString);
            conn.Open();
            return candidate;
        }
        catch { }
    }

    return string.IsNullOrWhiteSpace(configured)
        ? "Server=(localdb)\\MSSQLLocalDB;Database=CafePOS;Integrated Security=True;TrustServerCertificate=True;"
        : configured;
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IPosService, PosService>();
// Giai đoạn 4: Dùng DB services (EF Core / SQL Server).
// Khi chưa cấu hình connection string, Program.cs ném exception ngay khi AddDbContext truy cập.
// Nếu muốn fallback in-memory, chú thích 2 dòng Db* bên dưới và bỏ chú thích 2 dòng ProductService/OrderService.
builder.Services.AddScoped<IProductService, DbProductService>();
builder.Services.AddScoped<IOrderService, DbOrderService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<CafePOSManagement.Web.Services.Excel.ExcelCatalogService>();
builder.Services.AddHttpClient(); // Cần cho GeminiService
builder.Services.AddScoped<GeminiService>(); // Đăng ký service AI
// builder.Services.AddScoped<IProductService, ProductService>();   // in-memory fallback
// builder.Services.AddScoped<IOrderService, OrderService>();       // in-memory fallback
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Pos/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRequestLocalization();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        context.Response.Headers.Pragma = "no-cache";
    }
    await next();
});
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Pos}/{action=Index}/{id?}");

// Tự động khởi tạo / cập nhật CSDL trên máy mới (giúp máy thầy hoặc máy chấm thi chạy ngay không cần gõ lệnh)
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<CafePosDbContext>();
        try { db.Database.Migrate(); } catch { db.Database.EnsureCreated(); }

        // Đảm bảo bảng Orders luôn có cột CreatedByUserId kể cả trên DB cũ
        try
        {
            db.Database.ExecuteSqlRaw(@"
IF COL_LENGTH('dbo.Orders', 'CreatedByUserId') IS NULL
BEGIN
    ALTER TABLE [Orders] ADD [CreatedByUserId] varchar(40) NULL;
END
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Orders_CreatedByUserId' AND object_id = OBJECT_ID('dbo.Orders'))
BEGIN
    CREATE INDEX [IX_Orders_CreatedByUserId] ON [Orders] ([CreatedByUserId]);
END");
        }
        catch { }

        // Tự động đồng bộ các Category mới (của Kha: matcha, milktea, combo) nếu DB chưa có
        var existingCatIds = db.Categories.Select(c => c.Id).ToHashSet();
        var newCategories = new[]
        {
            new Category("matcha", "Matcha & Đá xay") { DisplayOrder = 8, IsActive = true, CreatedAt = DateTimeOffset.Now },
            new Category("milktea", "Trà sữa") { DisplayOrder = 9, IsActive = true, CreatedAt = DateTimeOffset.Now },
            new Category("combo", "Combo Tiết Kiệm (Deal Hời)") { DisplayOrder = 10, IsActive = true, CreatedAt = DateTimeOffset.Now }
        };
        foreach (var cat in newCategories)
        {
            if (!existingCatIds.Contains(cat.Id))
                db.Categories.Add(cat);
        }
        db.SaveChanges();

        // Đảm bảo bảng Ingredients luôn có cột UnitPrice kể cả trên DB cũ
        try
        {
            db.Database.ExecuteSqlRaw(@"
IF COL_LENGTH('dbo.Ingredients', 'UnitPrice') IS NULL
BEGIN
    ALTER TABLE [Ingredients] ADD [UnitPrice] decimal(18,2) NOT NULL CONSTRAINT [DF_Ingredients_UnitPrice] DEFAULT (0);
END");
        }
        catch { }

        // Tự động đồng bộ các Product mới (của Kha: p17 - p25) nếu DB chưa có
        var existingProdIds = db.Products.Select(p => p.Id).ToHashSet();
        var newProducts = new[]
        {
            new Product("p17", "Matcha Latte", "matcha", 35000, 29000, "https://images.unsplash.com/photo-1749280447307-31a68eb38673?auto=format&fit=crop&w=800&q=85") { IsAvailable = true, Description = "Matcha Latte — món đặc sắc của CafePOS." },
            new Product("p18", "Matcha Freeze", "matcha", 45000, 39000, "/images/menu/matcha-freeze.png") { IsAvailable = true, Description = "Matcha Freeze — món đặc sắc của CafePOS." },
            new Product("p19", "Cacao sữa", "matcha", null, 29000, "/images/menu/cacao-sua.png") { IsAvailable = true, Description = "Cacao sữa — món đặc sắc của CafePOS." },
            new Product("p20", "Trà sữa Oolong nướng", "milktea", 35000, 29000, "https://images.unsplash.com/photo-1692783029695-1956cd253e10?auto=format&fit=crop&w=800&q=85") { IsAvailable = true, Description = "Trà sữa Oolong nướng — món đặc sắc của CafePOS." },
            new Product("p21", "Hồng trà Macchiato", "milktea", 35000, 29000, "/images/menu/hong-tra-macchiato.png") { IsAvailable = true, Description = "Hồng trà Macchiato — món đặc sắc của CafePOS." },
            new Product("p22", "Trà sữa lài", "milktea", null, 25000, "/images/menu/tra-sua-lai.png") { IsAvailable = true, Description = "Trà sữa lài — món đặc sắc của CafePOS." },
            new Product("p23", "Combo Bữa Sáng: Cafe Kem Trứng + Bánh Mì Chấm", "combo", 60000, 49000, "/images/kiosk/banner1.png") { IsAvailable = true, Description = "Combo Bữa Sáng: Cafe Kem Trứng + Bánh Mì Chấm — món đặc sắc của CafePOS." },
            new Product("p24", "Combo Deal Hời: Bánh Cuộn Trà Xanh + Matcha Đá Xay", "combo", 88000, 79000, "/images/kiosk/banner2.png") { IsAvailable = true, Description = "Combo Deal Hời: Bánh Cuộn Trà Xanh + Matcha Đá Xay — món đặc sắc của CafePOS." },
            new Product("p25", "Combo Deal Sốc: Trà Sữa Ô Lông + Bánh Croissant Trứng Muối", "combo", 84000, 75000, "/images/kiosk/banner3.png") { IsAvailable = true, Description = "Combo Deal Sốc: Trà Sữa Ô Lông + Bánh Croissant Trứng Muối — món đặc sắc của CafePOS." },
            new Product("p26", "Bánh Croissant trứng muối", "snack", 60000, 55000, "/images/menu/croissant-trung-muoi.jpg") { IsAvailable = true, Description = "Bánh Croissant trứng muối — món đặc sắc của CafePOS." },
            new Product("p27", "Bánh cuộn trà xanh", "snack", 55000, 49000, "/images/menu/banh-cuon-tra-xanh.jpg") { IsAvailable = true, Description = "Bánh cuộn trà xanh — món đặc sắc của CafePOS." },
            new Product("p28", "Bánh su kem", "snack", 45000, 39000, "/images/menu/banh-su-kem.jpg") { IsAvailable = true, Description = "Bánh su kem — món đặc sắc của CafePOS." },
            new Product("p29", "Bánh mì bơ tỏi", "sandwich", 55000, 49000, "/images/menu/banh-mi-bo-toi.jpg") { IsAvailable = true, Description = "Bánh mì bơ tỏi — món đặc sắc của CafePOS." }
        };
        foreach (var prod in newProducts)
        {
            if (!existingProdIds.Contains(prod.Id))
                db.Products.Add(prod);
        }
        db.SaveChanges();

        // Nạp nguyên liệu (giá sỉ VN) và công thức chuẩn 25 món
        InventorySeeder.SeedAsync(db).GetAwaiter().GetResult();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Lưu ý CSDL] {ex.Message}");
    }
}

app.Run();
