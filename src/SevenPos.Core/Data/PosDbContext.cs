using Microsoft.EntityFrameworkCore;

namespace SevenPos.Core.Data;

public class PosDbContext(DbContextOptions<PosDbContext> options) : DbContext(options)
{
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<CashWithdrawal> CashWithdrawals => Set<CashWithdrawal>();
    public DbSet<Deposit> Deposits => Set<Deposit>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<GuestAddress> GuestAddresses => Set<GuestAddress>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ServiceLine> ServiceLines => Set<ServiceLine>();
    public DbSet<ModifierGroup> ModifierGroups => Set<ModifierGroup>();
    public DbSet<ModifierServiceLine> ModifierServiceLines => Set<ModifierServiceLine>();
    public DbSet<Modifier> Modifiers => Set<Modifier>();
    public DbSet<ProductModifier> ProductModifiers => Set<ProductModifier>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();
    public DbSet<BranchServiceLine> BranchServiceLines => Set<BranchServiceLine>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Garment> Garments => Set<Garment>();
    public DbSet<GarmentModifier> GarmentModifiers => Set<GarmentModifier>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<PromotionTarget> PromotionTargets => Set<PromotionTarget>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<TicketDiscount> TicketDiscounts => Set<TicketDiscount>();
    public DbSet<GarmentStatusChange> GarmentStatusChanges => Set<GarmentStatusChange>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<InvoiceRequest> InvoiceRequests => Set<InvoiceRequest>();
    public DbSet<TicketSettings> TicketSettings => Set<TicketSettings>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<ContractServiceLine> ContractServiceLines => Set<ContractServiceLine>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Store enums as text so the database is readable ("Cash" instead of 0).
        b.Properties<Enum>().HaveConversion<string>();
        b.Properties<decimal>().HavePrecision(12, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Currency>().HasIndex(x => x.Code).IsUnique();
        b.Entity<Currency>().Property(x => x.Code).HasMaxLength(3);
        b.Entity<Currency>().Property(x => x.Name).HasMaxLength(CurrencyService.MaxNameLength);
        b.Entity<Currency>().Property(x => x.Symbol).HasMaxLength(CurrencyService.MaxSymbolLength);
        b.Entity<Currency>().Property(x => x.Rate).HasPrecision(12, 4);

        // Config. Caja: one settings row per branch; a contract lists each service once.
        b.Entity<TicketSettings>().HasIndex(x => x.BranchId).IsUnique();
        b.Entity<TicketSettings>().Property(x => x.BusinessName).HasMaxLength(TicketSettingsService.MaxBusinessNameLength);
        b.Entity<TicketSettings>().Property(x => x.Rfc).HasMaxLength(TicketSettingsService.MaxRfcLength);
        b.Entity<TicketSettings>().Property(x => x.Footer).HasMaxLength(TicketSettingsService.MaxFooterLength);
        b.Entity<TicketSettings>().Property(x => x.LogoContentType).HasMaxLength(20);
        b.Entity<TicketSettings>().Property(x => x.TicketPrinterName).HasMaxLength(TicketSettingsService.MaxPrinterNameLength);
        b.Entity<TicketSettings>().Property(x => x.LabelPrinterName).HasMaxLength(TicketSettingsService.MaxPrinterNameLength);
        b.Entity<Contract>().Property(x => x.Title).HasMaxLength(TicketSettingsService.MaxContractTitleLength);
        b.Entity<Contract>().Property(x => x.Body).HasMaxLength(TicketSettingsService.MaxContractBodyLength);
        b.Entity<ContractServiceLine>().HasIndex(x => new { x.ContractId, x.ServiceLineId }).IsUnique();

        b.Entity<Branch>().HasIndex(x => x.Code).IsUnique();
        b.Entity<Branch>().Property(x => x.Code).HasMaxLength(10);
        b.Entity<Branch>().Property(x => x.Address).HasMaxLength(BranchService.MaxAddressLength);
        b.Entity<Branch>().Property(x => x.Phone).HasMaxLength(BranchService.MaxPhoneLength);
        b.Entity<Branch>().Property(x => x.Email).HasMaxLength(BranchService.MaxEmailLength);
        b.Entity<User>().Property(x => x.Phone).HasMaxLength(ContactRules.MaxPhoneLength);
        b.Entity<User>().Property(x => x.Email).HasMaxLength(ContactRules.MaxEmailLength);
        // One active row per branch and service (ADR 0020).
        b.Entity<BranchServiceLine>().HasIndex(x => new { x.BranchId, x.ServiceLineId }).IsUnique().HasFilter("is_active");
        b.Entity<Guest>().HasIndex(x => x.Phone).IsUnique();
        // Rows created before this column existed get the migration time, not year 1.
        b.Entity<Guest>().Property(x => x.CreatedAtUtc).HasDefaultValueSql("now()");
        b.Entity<Ticket>().HasIndex(x => new { x.BranchId, x.Folio }).IsUnique();
        b.Entity<Ticket>().HasIndex(x => x.PublicOrderId).IsUnique();
        b.Entity<Ticket>().Property(x => x.ReceivedBy).HasMaxLength(DeliveryService.MaxReceiverLength);
        b.Entity<Garment>().HasIndex(x => x.Code).IsUnique();
        b.Entity<Garment>().Property(x => x.WeightKg).HasPrecision(12, 7);
        // Services from before this column existed get the standard, 72 hours.
        b.Entity<ServiceLine>().Property(x => x.MaxPromiseDays).HasDefaultValue(DeliveryPromise.StandardMaxDays);
        b.Entity<ProductModifier>().HasIndex(x => new { x.ProductId, x.ModifierId }).IsUnique();
        // Only active rows: a deactivated service or product doesn't block its name (catalog admin).
        b.Entity<ServiceLine>().HasIndex(x => x.Name).IsUnique().HasFilter("is_active");
        b.Entity<ModifierGroup>().HasIndex(x => x.Name).IsUnique().HasFilter("is_active");
        b.Entity<ModifierServiceLine>().HasIndex(x => new { x.ModifierId, x.ServiceLineId }).IsUnique();
        b.Entity<Modifier>().HasIndex(x => new { x.ModifierGroupId, x.Name }).IsUnique().HasFilter("is_active");
        b.Entity<Product>().HasIndex(x => new { x.ServiceLineId, x.Name }).IsUnique().HasFilter("is_active");
        b.Entity<Payment>().HasIndex(x => x.ShiftId);
        // Promotions and coupons (ADR 0019). A coupon code is unique among active coupons; codes are stored upper case.
        b.Entity<Coupon>().HasIndex(x => x.Code).IsUnique().HasFilter("is_active");
        b.Entity<Coupon>().Property(x => x.Code).HasMaxLength(PromotionAdminService.MaxCodeLength);
        b.Entity<Promotion>().Property(x => x.Percent).HasPrecision(5, 2);
        // A set of days, stored as its number (1 = Sunday … 64 = Saturday, 127 = every day).
        b.Entity<Promotion>().Property(x => x.Days).HasConversion<int>();
        b.Entity<PromotionTarget>().HasOne<ServiceLine>().WithMany().HasForeignKey(x => x.ServiceLineId);
        b.Entity<PromotionTarget>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
        b.Entity<PromotionTarget>().ToTable(t => t.HasCheckConstraint("ck_promotion_targets_one_target",
            "(service_line_id IS NULL) <> (product_id IS NULL)"));
        b.Entity<Promotion>().HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId);
        b.Entity<TicketDiscount>().ToTable(t => t.HasCheckConstraint("ck_ticket_discounts_amount_positive", "amount > 0"));
        b.Entity<GarmentStatusChange>().HasIndex(x => new { x.GarmentId, x.ChangedAtUtc });
        b.Entity<Payment>().ToTable(t =>
        {
            t.HasCheckConstraint("ck_payments_amount_positive", "amount > 0");
            // Card type and brand belong to card payments only.
            t.HasCheckConstraint("ck_payments_card_details_only_for_cards",
                "method = 'Card' OR (card_type IS NULL AND card_brand IS NULL)");
            // Recibido belongs to cash payments only and is never less than what stays in the drawer.
            t.HasCheckConstraint("ck_payments_cash_received_only_for_cash",
                "cash_received IS NULL OR (method = 'Cash' AND cash_received >= amount)");
        });
        // The bills the customer handed over: a small list read only with its payment, so it lives in a jsonb column.
        b.Entity<Payment>().OwnsMany(x => x.ReceivedBills, o => o.ToJson());
        // Counts and deposit details are small lists read only with their row, so they live in jsonb columns too.
        b.Entity<Shift>().OwnsMany(x => x.CashCount, o => o.ToJson());
        b.Entity<Shift>().OwnsMany(x => x.CardCount, o => o.ToJson());
        b.Entity<Deposit>().OwnsMany(x => x.Bills, o => o.ToJson());
        b.Entity<Deposit>().OwnsMany(x => x.Cards, o => o.ToJson());
        b.Entity<Deposit>().HasIndex(x => x.ShiftId);
        b.Entity<Deposit>().ToTable(t => t.HasCheckConstraint("ck_deposits_amount_positive", "amount > 0"));
        // Shifts by branch (reports), and the rule "one cash drawer per branch: at most one open shift".
        b.Entity<Shift>().HasIndex(x => x.BranchId, "ix_shifts_branch_id").HasDatabaseName("ix_shifts_branch_id");
        b.Entity<Shift>().HasIndex(x => x.BranchId, "ix_shifts_open_per_branch").HasDatabaseName("ix_shifts_open_per_branch")
            .IsUnique().HasFilter("closed_at_utc IS NULL");
        b.Entity<PriceList>().HasIndex(x => x.Name).IsUnique();
        // One active list per tier: lists AA, B and C follow the one list A (ADR 0016).
        b.Entity<PriceList>().HasIndex(x => x.Tier).IsUnique().HasFilter("is_active");
        // One price per product per moment; also the index used to find the current price.
        b.Entity<PriceListItem>().HasIndex(x => new { x.PriceListId, x.ProductId, x.EffectiveFromUtc }).IsUnique();
        b.Entity<Modifier>().Property(x => x.ChargeValue).HasPrecision(12, 4);
        // One invoice request per ticket; the guest's latest one fills the next form.
        b.Entity<InvoiceRequest>().HasIndex(x => x.TicketId).IsUnique();
        b.Entity<InvoiceRequest>().HasIndex(x => x.GuestId);
        b.Entity<InvoiceRequest>(e =>
        {
            e.Property(x => x.Rfc).HasMaxLength(13);
            e.Property(x => x.PostalCode).HasMaxLength(5);
            e.Property(x => x.LegalName).HasMaxLength(300);
            e.Property(x => x.TaxRegime).HasMaxLength(3);
            e.Property(x => x.CfdiUse).HasMaxLength(4);
            e.Property(x => x.Email).HasMaxLength(254);
        });

        ConfigureForeignKeys(b);

        // Business data is never deleted (see docs/data-rules.md §2), so the database
        // refuses to delete any row that other rows still point to.
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;
    }

    /// <summary>
    /// Relationships whose entity has only the ID column and no navigation property.
    /// Without this, EF Core would not create a real foreign key for them.
    /// </summary>
    private static void ConfigureForeignKeys(ModelBuilder b)
    {
        b.Entity<Attendance>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<Attendance>().HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId);

        b.Entity<Shift>().HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId);
        b.Entity<Shift>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<Shift>().HasOne<User>().WithMany().HasForeignKey(x => x.ClosedByUserId);
        b.Entity<CashWithdrawal>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<Deposit>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<Payment>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);

        b.Entity<AuditLog>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        b.Entity<AuditLog>().HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId);

        b.Entity<Ticket>().HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId);
        b.Entity<Ticket>().HasOne<User>().WithMany().HasForeignKey(x => x.CashierId);
        b.Entity<Ticket>().HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId);
        b.Entity<Ticket>().HasOne<User>().WithMany().HasForeignKey(x => x.DeliveredByUserId);

        b.Entity<GarmentStatusChange>().HasOne<Garment>().WithMany().HasForeignKey(x => x.GarmentId);
        b.Entity<GarmentStatusChange>().HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId);
        b.Entity<GarmentStatusChange>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);

        b.Entity<PriceListItem>().HasOne<User>().WithMany().HasForeignKey(x => x.SetByUserId);

        b.Entity<InvoiceRequest>().HasOne<Guest>().WithMany().HasForeignKey(x => x.GuestId);
        b.Entity<InvoiceRequest>().HasOne<User>().WithMany().HasForeignKey(x => x.RequestedByUserId);
    }

    /// <summary>Automatically flags every change as pending sync.</summary>
    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        MarkChanges();
        return base.SaveChangesAsync(ct);
    }

    public override int SaveChanges()
    {
        MarkChanges();
        return base.SaveChanges();
    }

    private void MarkChanges()
    {
        var now = DateTime.UtcNow;
        foreach (var e in ChangeTracker.Entries<SyncEntity>())
        {
            if (e.State is EntityState.Added or EntityState.Modified)
            {
                e.Entity.LastModifiedUtc = now;
                e.Entity.SyncStatus = SyncStatus.Pending;
            }
        }
    }
}
