using System.Security.Claims;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
using CafePOSManagement.Web.Models.ViewModels;
using CafePOSManagement.Web.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Controllers;

[Authorize(Policy = "EmployeeOrManager")]
public sealed class ActiveOrdersController(
    CafePosDbContext db,
    IInventoryService inventoryService,
    TimeProvider clock) : Controller
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private const int OverdueThresholdMinutes = 20;

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Index(string? scope, string? search, CancellationToken ct)
    {
        var normalizedScope = string.Equals(scope, "recent", StringComparison.OrdinalIgnoreCase)
            ? "recent"
            : "today";
        var normalizedSearch = search?.Trim() ?? string.Empty;

        var nowUtc = clock.GetUtcNow();
        var nowVn = nowUtc.ToOffset(VietnamOffset);
        var todayStartVn = new DateTimeOffset(nowVn.Date, VietnamOffset);

        var pendingRaw = await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p!.Category)
            .Include(o => o.CreatedByUser)
            .Where(o => o.Status == "Đang chuẩn bị" || o.Status == "Chờ nhận món")
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(ct);

        var completedQuery = db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p!.Category)
            .Include(o => o.CreatedByUser)
            .Where(o => o.Status == "Hoàn thành");

        List<Order> completedRaw;
        if (normalizedScope == "today")
        {
            completedRaw = await completedQuery
                .Where(o => o.CreatedAt >= todayStartVn)
                .OrderByDescending(o => o.CreatedAt)
                .ToListAsync(ct);
        }
        else
        {
            completedRaw = await completedQuery
                .OrderByDescending(o => o.CreatedAt)
                .Take(25)
                .ToListAsync(ct);
        }

        if (!string.IsNullOrEmpty(normalizedSearch))
        {
            pendingRaw = pendingRaw.Where(o => MatchesSearch(o, normalizedSearch)).ToList();
            completedRaw = completedRaw.Where(o => MatchesSearch(o, normalizedSearch)).ToList();
        }

        var productIds = pendingRaw
            .Concat(completedRaw)
            .SelectMany(o => o.Items)
            .Select(i => i.ProductId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var recipesByProduct = new Dictionary<string, List<ProductRecipe>>(StringComparer.OrdinalIgnoreCase);
        if (productIds.Count > 0)
        {
            var recipeRows = await db.ProductRecipes
                .AsNoTracking()
                .Include(r => r.Ingredient)
                .Where(r => productIds.Contains(r.ProductId) && r.Ingredient != null)
                .OrderBy(r => r.Ingredient!.Name)
                .ToListAsync(ct);

            foreach (var group in recipeRows.GroupBy(r => r.ProductId, StringComparer.OrdinalIgnoreCase))
            {
                recipesByProduct[group.Key] = group.ToList();
            }
        }

        var pendingCards = pendingRaw
            .Select(o => MapOrderCard(o, recipesByProduct, nowUtc, isCompleted: false))
            .ToList();

        var completedCards = completedRaw
            .Select(o => MapOrderCard(o, recipesByProduct, nowUtc, isCompleted: true))
            .ToList();

        var model = new ActiveOrdersIndexViewModel
        {
            Scope = normalizedScope,
            Search = normalizedSearch,
            PendingOrders = pendingCards,
            CompletedOrders = completedCards,
            PreparingCount = pendingCards.Count(o => o.Status == "Đang chuẩn bị"),
            WaitingPickupCount = pendingCards.Count(o => o.Status == "Chờ nhận món"),
            OverdueCount = pendingCards.Count(o => o.IsOverdue),
            CompletedCount = completedCards.Count,
            NoteOrderCount = pendingCards.Count(o => o.HasNote),
            IsManager = User.IsInRole("Manager")
        };

        ViewData["Title"] = "Đơn đang làm";
        ViewData["PageClass"] = "management-page";
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(
        long id,
        string newStatus,
        string? scope,
        string? search,
        CancellationToken ct)
    {
        var normalizedScope = string.Equals(scope, "recent", StringComparison.OrdinalIgnoreCase)
            ? "recent"
            : "today";
        var normalizedSearch = search?.Trim() ?? string.Empty;

        var current = await db.Orders
            .AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new { o.Id, o.OrderNumber, o.Status, o.CardId })
            .FirstOrDefaultAsync(ct);

        if (current is null)
        {
            TempData["ActiveOrderError"] = "Không tìm thấy đơn hàng cần cập nhật.";
            return RedirectToAction(nameof(Index), new { scope = normalizedScope, search = normalizedSearch });
        }

        if (current.Status is "Hoàn thành" or "Hủy đơn" or "Đã hủy")
        {
            TempData["ActiveOrderError"] = $"Không thể thay đổi trạng thái đơn {current.OrderNumber} vì đã \"{current.Status}\".";
            return RedirectToAction(nameof(Index), new { scope = normalizedScope, search = normalizedSearch });
        }

        if (newStatus is not ("Chờ nhận món" or "Hoàn thành" or "Hủy đơn"))
        {
            TempData["ActiveOrderError"] = "Trạng thái cập nhật không hợp lệ.";
            return RedirectToAction(nameof(Index), new { scope = normalizedScope, search = normalizedSearch });
        }

        DateTimeOffset? completedAt = newStatus is "Hoàn thành" or "Hủy đơn" ? clock.GetUtcNow() : null;
        var affected = await db.Orders
            .Where(o => o.Id == id && o.Status != "Hoàn thành" && o.Status != "Hủy đơn" && o.Status != "Đã hủy")
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, newStatus)
                .SetProperty(o => o.OrderStatus, newStatus)
                .SetProperty(o => o.CompletedAt, completedAt), ct);

        if (affected == 0)
        {
            TempData["ActiveOrderError"] = $"Đơn {current.OrderNumber} đã được cập nhật trước đó. Vui lòng kiểm tra lại.";
            return RedirectToAction(nameof(Index), new { scope = normalizedScope, search = normalizedSearch });
        }

        if (!string.IsNullOrEmpty(current.CardId) && newStatus is "Hoàn thành" or "Hủy đơn")
        {
            await db.Cards
                .Where(c => c.Id == current.CardId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsOccupied, false), ct);
        }

        if (newStatus == "Hủy đơn")
        {
            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            await inventoryService.RestoreIngredientsForCanceledOrderAsync(id, currentUserId, ct);
            TempData["ActiveOrderNotice"] = $"Đã hủy đơn {current.OrderNumber} và hoàn trả nguyên liệu về kho (đã đồng bộ Hóa đơn).";
        }
        else if (newStatus == "Hoàn thành")
        {
            TempData["ActiveOrderNotice"] = $"Đã hoàn thành đơn {current.OrderNumber} và chuyển sang mục Đã làm xong (đã đồng bộ Hóa đơn).";
        }
        else
        {
            TempData["ActiveOrderNotice"] = $"Đã chuyển đơn {current.OrderNumber} sang trạng thái \"{newStatus}\" (đã đồng bộ Hóa đơn).";
        }

        return RedirectToAction(nameof(Index), new { scope = normalizedScope, search = normalizedSearch });
    }

    private static bool MatchesSearch(Order order, string search)
    {
        if (order.OrderNumber.Contains(search, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.IsNullOrWhiteSpace(order.Note) && order.Note.Contains(search, StringComparison.OrdinalIgnoreCase))
            return true;

        return order.Items.Any(i => i.ProductName.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    private static ActiveOrderCardViewModel MapOrderCard(
        Order order,
        IReadOnlyDictionary<string, List<ProductRecipe>> recipesByProduct,
        DateTimeOffset nowUtc,
        bool isCompleted)
    {
        var elapsedMinutes = Math.Max(0, (int)Math.Floor((nowUtc - order.CreatedAt).TotalMinutes));
        var isOverdue = !isCompleted && elapsedMinutes >= OverdueThresholdMinutes;
        var note = order.Note?.Trim() ?? string.Empty;
        var isKiosk = string.IsNullOrWhiteSpace(order.CreatedByUserId);

        var items = order.Items
            .Select(item =>
            {
                var isSizeL = note.Contains($"{item.ProductName} (Size L", StringComparison.OrdinalIgnoreCase);
                var recipeLines = new List<ActiveOrderRecipeLineViewModel>();
                if (recipesByProduct.TryGetValue(item.ProductId, out var recipes))
                {
                    foreach (var r in recipes)
                    {
                        if (r.Ingredient is null) continue;
                        var unitLower = r.Ingredient.Unit.Trim().ToLowerInvariant();
                        var isCountUnit = unitLower is "cái" or "hộp" or "gói" or "cặp" or "quả" or "lát";
                        var qtyPerUnit = isSizeL
                            ? (r.SizeLQuantityRequired ?? (isCountUnit ? r.QuantityRequired : Math.Round(r.QuantityRequired * 1.25m, 0, MidpointRounding.AwayFromZero)))
                            : r.QuantityRequired;

                        recipeLines.Add(new ActiveOrderRecipeLineViewModel(
                            IngredientCode: r.Ingredient.Code,
                            IngredientName: r.Ingredient.Name,
                            Unit: r.Ingredient.Unit,
                            QtyPerUnit: qtyPerUnit,
                            TotalQtyForOrder: qtyPerUnit * item.Quantity,
                            CurrentStock: r.Ingredient.StockQuantity,
                            MinThreshold: r.Ingredient.MinThreshold,
                            IsLowStock: r.Ingredient.StockQuantity <= r.Ingredient.MinThreshold));
                    }
                }

                var categoryName = item.Product?.Category?.Name ?? "Thực đơn";
                var displayName = isSizeL ? $"{item.ProductName} (Size L)" : item.ProductName;
                return new ActiveOrderItemViewModel(
                    ProductId: item.ProductId,
                    ProductName: displayName,
                    Quantity: item.Quantity,
                    CategoryName: categoryName,
                    RecipeLines: recipeLines);
            })
            .ToList();

        return new ActiveOrderCardViewModel(
            Id: order.Id,
            OrderNumber: order.OrderNumber,
            Status: order.Status,
            OrderTypeText: FormatOrderType(order.OrderType),
            PaymentMethodText: FormatPaymentMethod(order.PaymentMethod),
            Channel: isKiosk ? "Kiosk" : "POS",
            CashierName: isKiosk ? "Khách tự đặt" : (order.CreatedByUser?.FullName ?? "Nhân viên"),
            Note: note,
            HasNote: !string.IsNullOrWhiteSpace(note),
            Total: order.Total,
            CreatedAtVn: order.CreatedAt.ToOffset(VietnamOffset),
            ElapsedMinutes: elapsedMinutes,
            ElapsedText: FormatElapsed(elapsedMinutes, isOverdue),
            IsOverdue: isOverdue,
            Items: items);
    }

    private static string FormatOrderType(string? orderType) => orderType switch
    {
        "pickup" or "Mang đi" => "Mang đi",
        "dinein" or "Tại bàn" => "Tại bàn",
        "delivery" or "Giao hàng" => "Giao hàng",
        _ => string.IsNullOrWhiteSpace(orderType) ? "Mang đi" : orderType
    };

    private static string FormatPaymentMethod(string? paymentMethod) => paymentMethod switch
    {
        "cash" or "Tiền mặt" => "Tiền mặt",
        "card" or "Thẻ ngân hàng" => "Thẻ ngân hàng",
        "wallet" or "Ví điện tử" => "Ví điện tử",
        _ => string.IsNullOrWhiteSpace(paymentMethod) ? "Tiền mặt" : paymentMethod
    };

    private static string FormatElapsed(int minutes, bool isOverdue)
    {
        if (minutes < 1) return "Vừa đặt";
        if (minutes < 60) return isOverdue ? $"Trễ {minutes} phút" : $"{minutes} phút";
        var hours = minutes / 60;
        var remain = minutes % 60;
        var span = remain > 0 ? $"{hours}g {remain}p" : $"{hours} giờ";
        return isOverdue ? $"Trễ {span}" : span;
    }
}
