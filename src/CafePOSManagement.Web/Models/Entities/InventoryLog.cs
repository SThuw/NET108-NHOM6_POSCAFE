using System.ComponentModel.DataAnnotations;

namespace CafePOSManagement.Web.Models.Entities;

/// <summary>
/// Lịch sử biến động tồn kho (nhập kho, trừ kho khi bán đơn, kiểm kê).
/// </summary>
public class InventoryLog
{
    public long Id { get; set; }

    [Required]
    [MaxLength(40)]
    public string IngredientId { get; set; } = string.Empty;
    public Ingredient? Ingredient { get; set; }

    /// <summary>
    /// Số lượng thay đổi (+ nếu nhập kho, - nếu xuất/trừ kho khi bán).
    /// </summary>
    public decimal ChangeAmount { get; set; }

    [Required]
    [MaxLength(200)]
    public string Reason { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? CreatedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
