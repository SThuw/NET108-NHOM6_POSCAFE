namespace CafePOSManagement.Web.Services.Interfaces;

public interface IInventoryService
{
    Task DeductIngredientsForOrderAsync(
        long orderId,
        string? userId,
        CancellationToken ct = default);

    Task AdjustIngredientsForUpdatedOrderAsync(
        long orderId,
        string? userId,
        CancellationToken ct = default);

    Task RestoreIngredientsForCanceledOrderAsync(
        long orderId,
        string? userId,
        CancellationToken ct = default);
}