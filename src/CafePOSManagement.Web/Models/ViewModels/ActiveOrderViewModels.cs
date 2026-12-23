namespace CafePOSManagement.Web.Models.ViewModels;

public sealed record ActiveOrderRecipeLineViewModel(
    string IngredientCode,
    string IngredientName,
    string Unit,
    decimal QtyPerUnit,
    decimal TotalQtyForOrder,
    decimal CurrentStock,
    decimal MinThreshold,
    bool IsLowStock);

public sealed record ActiveOrderItemViewModel(
    string ProductId,
    string ProductName,
    int Quantity,
    string CategoryName,
    IReadOnlyList<ActiveOrderRecipeLineViewModel> RecipeLines);

public sealed record ActiveOrderCardViewModel(
    long Id,
    string OrderNumber,
    string Status,
    string OrderTypeText,
    string PaymentMethodText,
    string Channel,
    string CashierName,
    string Note,
    bool HasNote,
    decimal Total,
    DateTimeOffset CreatedAtVn,
    int ElapsedMinutes,
    string ElapsedText,
    bool IsOverdue,
    IReadOnlyList<ActiveOrderItemViewModel> Items);

public sealed class ActiveOrdersIndexViewModel
{
    public string Scope { get; init; } = "today";
    public string Search { get; init; } = "";
    public IReadOnlyList<ActiveOrderCardViewModel> PendingOrders { get; init; } = [];
    public IReadOnlyList<ActiveOrderCardViewModel> CompletedOrders { get; init; } = [];
    public int PreparingCount { get; init; }
    public int WaitingPickupCount { get; init; }
    public int OverdueCount { get; init; }
    public int CompletedCount { get; init; }
    public int NoteOrderCount { get; init; }
    public bool IsManager { get; init; }
}
