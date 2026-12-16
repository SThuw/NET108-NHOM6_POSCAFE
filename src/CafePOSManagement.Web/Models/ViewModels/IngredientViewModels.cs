namespace CafePOSManagement.Web.Models.ViewModels;

public sealed record IngredientRowViewModel(
    string Id,
    string Code,
    string Name,
    string Unit,
    decimal UsedQuantity,
    decimal StockQuantity,
    decimal MinThreshold,
    decimal UnitPrice,
    decimal StockValue,
    int RecipeCount,
    bool IsActive);

public sealed class IngredientIndexViewModel
{
    public IReadOnlyList<IngredientRowViewModel> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public int LowStockCount { get; init; }
    public decimal TotalStockValue { get; init; }
    public decimal TotalUsedCost { get; init; }
}
