namespace CafePOSManagement.Web.Services.Interfaces;

public interface IInventoryService
{
    Task DeductIngredientsForOrderAsync(
        long orderId,
        string? userId,
        CancellationToken ct = default);
}