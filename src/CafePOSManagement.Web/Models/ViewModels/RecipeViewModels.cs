using CafePOSManagement.Web.Models.Entities;

namespace CafePOSManagement.Web.Models.ViewModels;

public sealed record RecipeProductSummaryItem(
    string ProductId,
    string ProductName,
    string CategoryId,
    string CategoryName,
    string ImageUrl,
    decimal Price,
    bool IsAvailable,
    int IngredientCount);

public sealed class RecipeIndexViewModel
{
    public string Search { get; init; } = string.Empty;
    public string CategoryId { get; init; } = string.Empty;
    public string Status { get; init; } = "all";
    public IReadOnlyList<Category> Categories { get; init; } = [];
    public IReadOnlyList<RecipeProductSummaryItem> Products { get; init; } = [];
    public int TotalProducts { get; init; }
    public int ConfiguredCount { get; init; }
    public int MissingCount { get; init; }
}

public sealed record RecipeIngredientOption(
    string Id,
    string Code,
    string Name,
    string Unit,
    decimal StockQuantity)
{
    public string DisplayText => $"{Name} ({Code}) - {Unit} | Tồn: {StockQuantity:0.##}";
}

public sealed record StandardRecipeSuggestionItem(string IngredientName, string AmountText);

public sealed record StandardRecipeSuggestion(
    string ProductId,
    string ProductName,
    IReadOnlyList<StandardRecipeSuggestionItem> Items,
    string? Note = null);

public sealed class RecipeManageViewModel
{
    public required Product Product { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public IReadOnlyList<ProductRecipe> Items { get; init; } = [];
    public IReadOnlyList<RecipeIngredientOption> AvailableIngredients { get; init; } = [];
    public int TotalActiveIngredients { get; init; }
    public StandardRecipeSuggestion? StandardSuggestion { get; init; }
}

public sealed class AddRecipeIngredientInput
{
    public string ProductId { get; set; } = string.Empty;
    public string IngredientId { get; set; } = string.Empty;
    public string QuantityRequiredRaw { get; set; } = string.Empty;
}
