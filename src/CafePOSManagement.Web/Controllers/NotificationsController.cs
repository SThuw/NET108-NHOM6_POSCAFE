using CafePOSManagement.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Controllers;

[Authorize(Policy = "EmployeeOrManager")]
public sealed class NotificationsController(CafePosDbContext db, TimeProvider clock) : Controller
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private const int OverdueThresholdMinutes = 20;

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Summary(CancellationToken ct)
    {
        var isManager = User.IsInRole("Manager");
        var nowUtc = clock.GetUtcNow();
        var nowVn = nowUtc.ToOffset(VietnamOffset);
        var overdueCutoff = nowUtc.AddMinutes(-OverdueThresholdMinutes);
        var todayStartVn = new DateTimeOffset(nowVn.Date, VietnamOffset);

        // 1. BÁO ĐỘNG ĐỎ: Đơn hàng quá 20 phút chưa giao / chưa hoàn thành
        var activePendingRaw = await db.Orders
            .AsNoTracking()
            .Where(o => o.Status == "Đang chuẩn bị" || o.Status == "Chờ nhận món")
            .OrderBy(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                o.Status,
                o.OrderType,
                o.Total,
                o.CreatedByUserId,
                o.CreatedAt
            })
            .ToListAsync(ct);

        var overdueOrders = activePendingRaw
            .Where(o => o.CreatedAt <= overdueCutoff)
            .Select(o =>
            {
                var elapsedMinutes = Math.Max(OverdueThresholdMinutes, (int)Math.Floor((nowUtc - o.CreatedAt).TotalMinutes));
                return new
                {
                    id = o.Id,
                    orderNumber = o.OrderNumber,
                    status = o.Status,
                    orderTypeText = FormatOrderType(o.OrderType),
                    channel = string.IsNullOrWhiteSpace(o.CreatedByUserId) ? "Kiosk" : "POS",
                    total = o.Total,
                    elapsedMinutes,
                    elapsedText = FormatElapsed(elapsedMinutes),
                    createdAtText = o.CreatedAt.ToOffset(VietnamOffset).ToString("dd/MM HH:mm")
                };
            })
            .Take(8)
            .ToList();

        var overdueOrderCount = activePendingRaw.Count(o => o.CreatedAt <= overdueCutoff);

        // 2. BÁO ĐỘNG ĐỎ: Nguyên liệu chạm mức báo động đỏ / hết hàng (KHÔNG spam log trừ từng ly)
        var lowStockItems = await db.Ingredients
            .AsNoTracking()
            .Where(i => i.IsActive && i.StockQuantity <= i.MinThreshold)
            .OrderBy(i => i.StockQuantity <= 0 ? 0 : 1)
            .ThenBy(i => i.StockQuantity)
            .ThenBy(i => i.Name)
            .Select(i => new
            {
                id = i.Id,
                code = i.Code,
                name = i.Name,
                unit = i.Unit,
                stockQuantity = i.StockQuantity,
                minThreshold = i.MinThreshold,
                isOutOfStock = i.StockQuantity <= 0
            })
            .ToListAsync(ct);

        var outOfStockCount = lowStockItems.Count(i => i.isOutOfStock);

        // 3. CẦN CHÚ Ý: Đơn khách tự đặt từ Kiosk trong 20 phút gần nhất đang chờ pha chế
        var kioskPendingRaw = activePendingRaw
            .Where(o => string.IsNullOrWhiteSpace(o.CreatedByUserId) && o.CreatedAt > overdueCutoff)
            .OrderByDescending(o => o.CreatedAt)
            .ToList();

        var kioskPendingOrders = kioskPendingRaw
            .Take(5)
            .Select(o =>
            {
                var elapsedMinutes = Math.Max(0, (int)Math.Floor((nowUtc - o.CreatedAt).TotalMinutes));
                return new
                {
                    id = o.Id,
                    orderNumber = o.OrderNumber,
                    status = o.Status,
                    orderTypeText = FormatOrderType(o.OrderType),
                    total = o.Total,
                    elapsedMinutes,
                    elapsedText = elapsedMinutes == 0 ? "Vừa đặt" : $"{elapsedMinutes} phút trước",
                    createdAtText = o.CreatedAt.ToOffset(VietnamOffset).ToString("HH:mm")
                };
            })
            .ToList();

        var kioskPendingCount = kioskPendingRaw.Count;

        // 4. Quản lý: Món đang bán chưa cấu hình công thức
        var missingRecipes = new List<object>();
        var missingRecipeCount = 0;

        // 5. Quản lý: Đơn bị hủy hôm nay
        var canceledToday = new List<object>();
        var canceledTodayCount = 0;

        if (isManager)
        {
            var configuredProductIds = await db.ProductRecipes
                .AsNoTracking()
                .Select(r => r.ProductId)
                .Distinct()
                .ToListAsync(ct);

            var missingQuery = db.Products
                .AsNoTracking()
                .Where(p => p.IsAvailable && !configuredProductIds.Contains(p.Id));

            missingRecipeCount = await missingQuery.CountAsync(ct);

            var missingRows = await missingQuery
                .OrderBy(p => p.Name)
                .Take(5)
                .Select(p => new { id = p.Id, name = p.Name })
                .ToListAsync(ct);

            missingRecipes = missingRows.Cast<object>().ToList();

            var canceledQuery = db.Orders
                .AsNoTracking()
                .Where(o => (o.Status == "Hủy đơn" || o.Status == "Đã hủy") && o.CreatedAt >= todayStartVn);

            canceledTodayCount = await canceledQuery.CountAsync(ct);

            var canceledRows = await canceledQuery
                .OrderByDescending(o => o.CreatedAt)
                .Take(5)
                .Select(o => new
                {
                    o.Id,
                    o.OrderNumber,
                    o.Status,
                    o.Total,
                    o.CreatedAt
                })
                .ToListAsync(ct);

            canceledToday = canceledRows.Select(o => (object)new
            {
                id = o.Id,
                orderNumber = o.OrderNumber,
                status = o.Status,
                total = o.Total,
                createdAtText = o.CreatedAt.ToOffset(VietnamOffset).ToString("HH:mm")
            }).ToList();
        }

        var criticalCount = overdueOrderCount + lowStockItems.Count;
        var totalAlerts = criticalCount + kioskPendingCount + (isManager ? missingRecipeCount + canceledTodayCount : 0);

        return Json(new
        {
            isManager,
            updatedAt = nowVn.ToString("HH:mm"),
            overdueThresholdMinutes = OverdueThresholdMinutes,
            criticalCount,
            totalAlerts,
            overdueOrderCount,
            overdueOrders,
            lowStockCount = lowStockItems.Count,
            outOfStockCount,
            lowStock = lowStockItems,
            kioskPendingCount,
            kioskPendingOrders,
            missingRecipeCount,
            missingRecipes,
            canceledTodayCount,
            canceledToday
        });
    }

    private static string FormatOrderType(string orderType) => orderType switch
    {
        "pickup" => "Mang đi",
        "dinein" => "Tại bàn",
        "delivery" => "Giao hàng",
        _ => orderType
    };

    private static string FormatElapsed(int minutes)
    {
        if (minutes < 60) return $"Trễ {minutes} phút";
        var hours = minutes / 60;
        var mins = minutes % 60;
        return mins == 0 ? $"Trễ {hours} giờ" : $"Trễ {hours} giờ {mins} phút";
    }
}
