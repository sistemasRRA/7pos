namespace SevenPos.Core.Promotions;

/// <summary>
/// Doc: Cupón / Código. A code the cashier types to give a Cupón-type promotion. Optional expiry (last valid
/// day, Mexico City) and maximum uses (0 = unlimited). Enabled is "Activo"; IsActive false means deleted.
/// </summary>
public class Coupon : SyncEntity
{
    /// <summary>Upper case letters and numbers, unique among active coupons.</summary>
    public required string Code { get; set; }
    public Guid PromotionId { get; set; }
    public Promotion? Promotion { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    /// <summary>0 = unlimited.</summary>
    public int MaxUses { get; set; }
    public bool Enabled { get; set; }
}
