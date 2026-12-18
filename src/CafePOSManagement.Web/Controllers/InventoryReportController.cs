using CafePOSManagement.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Controllers;

[Authorize(Policy = "ManagerOnly")]
public sealed class InventoryReportController(CafePosDbContext db, TimeProvider clock) : Controller
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private const int MaxLogRows = 200;

    [HttpGet]
    public async Task<IActionResult> Index(
        string? ingredientId,
        DateTime? fromDate,
        DateTime? toDate,
        CancellationToken cancellationToken)
    {
        var today = clock.GetUtcNow().ToOffset(VietnamOffset).Date;
        var resolvedTo = toDate?.Date ?? today;
        var resolvedFrom = fromDate?.Date ?? today.AddDays(-30);

        var ingredientOptions = await db.Ingredients
            .AsNoTracking()
            .OrderBy(i => i.Name)
            .Select(i => new IngredientFilterOptionViewModel(i.Id, i.Code, i.Name, i.Unit))
            .ToListAsync(cancellationToken);

        var totalIngredients = await db.Ingredients.AsNoTracking().CountAsync(cancellationToken);
        var lowStockCount = await db.Ingredients.AsNoTracking()
            .CountAsync(i => i.IsActive && i.StockQuantity <= i.MinThreshold, cancellationToken);

        if (resolvedFrom > resolvedTo)
        {
            return View(new InventoryReportViewModel
            {
                IngredientOptions = ingredientOptions,
                TotalIngredientCount = totalIngredients,
                LowStockCount = lowStockCount,
                SelectedIngredientId = ingredientId,
                FromDate = resolvedFrom.ToString("yyyy-MM-dd"),
                ToDate = resolvedTo.ToString("yyyy-MM-dd"),
                InvalidRange = true,
                Message = "Ngày bắt đầu không được lớn hơn ngày kết thúc."
            });
        }

        var fromOffset = new DateTimeOffset(resolvedFrom, VietnamOffset);
        var toOffsetExclusive = new DateTimeOffset(resolvedTo.AddDays(1), VietnamOffset);

        var query = db.InventoryLogs
            .AsNoTracking()
            .Include(l => l.Ingredient)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(ingredientId))
        {
            query = query.Where(l => l.IngredientId == ingredientId);
        }

        query = query.Where(l => l.CreatedAt >= fromOffset && l.CreatedAt < toOffsetExclusive);

        var rawLogs = await query
            .OrderByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.Id)
            .Take(MaxLogRows)
            .Select(l => new
            {
                l.Id,
                l.IngredientId,
                IngredientCode = l.Ingredient != null ? l.Ingredient.Code : "",
                IngredientName = l.Ingredient != null ? l.Ingredient.Name : "",
                Unit = l.Ingredient != null ? l.Ingredient.Unit : "",
                l.ChangeAmount,
                l.Reason,
                l.CreatedByUserId,
                l.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var userIds = rawLogs
            .Where(x => !string.IsNullOrWhiteSpace(x.CreatedByUserId))
            .Select(x => x.CreatedByUserId!)
            .Distinct()
            .ToList();

        var userNames = userIds.Count == 0
            ? new Dictionary<string, string>()
            : await db.Users
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        var logs = rawLogs.Select(x => new InventoryLogRowViewModel(
            x.Id,
            x.IngredientId,
            x.IngredientCode,
            x.IngredientName,
            x.Unit,
            x.ChangeAmount,
            x.Reason,
            string.IsNullOrWhiteSpace(x.CreatedByUserId)
                ? null
                : userNames.GetValueOrDefault(x.CreatedByUserId, x.CreatedByUserId),
            x.CreatedAt
        )).ToList();

        return View(new InventoryReportViewModel
        {
            Logs = logs,
            IngredientOptions = ingredientOptions,
            TotalIngredientCount = totalIngredients,
            LowStockCount = lowStockCount,
            SelectedIngredientId = ingredientId,
            FromDate = resolvedFrom.ToString("yyyy-MM-dd"),
            ToDate = resolvedTo.ToString("yyyy-MM-dd"),
            Message = logs.Count == 0
                ? "Không có biến động kho nào trong khoảng thời gian và bộ lọc đã chọn."
                : null
        });
    }
}

public sealed record InventoryLogRowViewModel(
    long Id,
    string IngredientId,
    string IngredientCode,
    string IngredientName,
    string Unit,
    decimal ChangeAmount,
    string Reason,
    string? CreatedByUserName,
    DateTimeOffset CreatedAt);

public sealed record IngredientFilterOptionViewModel(
    string Id,
    string Code,
    string Name,
    string Unit);

public sealed class InventoryReportViewModel
{
    public IReadOnlyList<InventoryLogRowViewModel> Logs { get; init; } = [];
    public IReadOnlyList<IngredientFilterOptionViewModel> IngredientOptions { get; init; } = [];
    public int TotalIngredientCount { get; init; }
    public int LowStockCount { get; init; }
    public string? SelectedIngredientId { get; init; }
    public string FromDate { get; init; } = string.Empty;
    public string ToDate { get; init; } = string.Empty;
    public string? Message { get; init; }
    public bool InvalidRange { get; init; }
}