using Microsoft.EntityFrameworkCore;
using SevenPos.Core.Data;

namespace SevenPos.Core.Settings;

public enum TicketSettingsError
{
    NotAllowed, BranchNotFound, InvalidBusinessName, InvalidRfc, InvalidAddress, InvalidPhone, InvalidFooter,
    InvalidLogo, LogoTooLarge, InvalidPrinterName,
    ContractNotFound, InvalidContractTitle, InvalidContractBody, DuplicateContractTitle, ServiceNotFound, ServiceInOtherContract,
}

/// <summary>Datos del Negocio. Address and phone are the branch's own (Sucursales); empty optional fields are null.</summary>
public record BusinessDetails(string Name, string? Rfc, string? Address, string? Phone, string? Footer);

/// <summary>Impresoras: the profiles and the printers' names on the branch's computer (Nombre QZ).</summary>
public record PrinterSettings(TicketPrinterProfile TicketPrinter, string? TicketPrinterName, LabelPrinterProfile LabelPrinter, string? LabelPrinterName);

/// <summary>What a contract card edits.</summary>
public record ContractInput(string Title, string Body, IReadOnlyCollection<Guid> ServiceLineIds);

/// <summary>A contract with its services, in service order.</summary>
public record ContractView(Guid Id, string Title, string Body, IReadOnlyList<Guid> ServiceLineIds);

public record ContractSave(ContractView? Contract, TicketSettingsError? Error);

public record ServiceOption(Guid Id, string Name);

/// <summary>Everything Config. Caja › Configuración Ticket shows for one branch.</summary>
public record CashRegisterSettings(
    Guid BranchId, string BranchName, BusinessDetails Business, byte[]? Logo, string? LogoContentType,
    PrinterSettings Printers, bool PrintGarmentLabels, IReadOnlyList<ContractView> Contracts, IReadOnlyList<ServiceOption> Services);

/// <summary>Config. Caja › Configuración Ticket, per branch, for an active Admin. Rules: docs/features/config-caja.md.</summary>
public class TicketSettingsService(IDbContextFactory<PosDbContext> dbFactory, TimeProvider clock)
{
    public const string DefaultBusinessName = "7Clean";
    public const string DefaultFooter = "Gracias por su preferencia";
    public const int MaxBusinessNameLength = 60;
    public const int MaxFooterLength = 120;
    public const int MaxRfcLength = 13;
    public const int MaxPrinterNameLength = 100;
    public const int MaxLogoBytes = 256 * 1024;
    public const int MaxContractTitleLength = 80;
    public const int MaxContractBodyLength = 4000;

    /// <summary>The branch's settings, or the defaults if it was never configured. Null for anyone but an active Admin, or an unknown branch.</summary>
    public async Task<CashRegisterSettings?> GetAsync(Guid actorUserId, Guid branchId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (await AdminGuard.ActiveAdminAsync(db, actorUserId) is null) return null;
        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == branchId);
        if (branch is null) return null;

        var settings = await db.TicketSettings.AsNoTracking().SingleOrDefaultAsync(s => s.BranchId == branchId) ?? Defaults(branchId);
        var services = await db.ServiceLines.AsNoTracking().Where(s => s.IsActive)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Select(s => new ServiceOption(s.Id, s.Name)).ToListAsync();
        var contracts = await db.Contracts.AsNoTracking()
            .Where(c => c.BranchId == branchId && c.IsActive)
            .OrderBy(c => c.Title)
            .Select(c => new ContractView(c.Id, c.Title, c.Body,
                c.Services.Where(s => s.IsActive)
                    .OrderBy(s => s.ServiceLine!.SortOrder).ThenBy(s => s.ServiceLine!.Name)
                    .Select(s => s.ServiceLineId).ToList()))
            .ToListAsync();

        return new(branch.Id, branch.Name,
            new BusinessDetails(settings.BusinessName, settings.Rfc, branch.Address, branch.Phone, settings.Footer),
            settings.Logo, settings.LogoContentType,
            new PrinterSettings(settings.TicketPrinter, settings.TicketPrinterName, settings.LabelPrinter, settings.LabelPrinterName),
            settings.PrintGarmentLabels, contracts, services);
    }

    /// <summary>Saves Datos del Negocio: name, RFC and footer for the ticket, and the branch's address and phone.</summary>
    public async Task<TicketSettingsError?> SaveBusinessAsync(Guid actorUserId, Guid branchId, BusinessDetails details)
    {
        var clean = details with
        {
            Name = details.Name.Trim(),
            Rfc = ContactRules.Optional(details.Rfc) is { } rfc ? InvoiceService.NormalizeRfc(rfc) : null,
            Address = ContactRules.Optional(details.Address),
            Phone = ContactRules.Optional(details.Phone),
            Footer = ContactRules.Optional(details.Footer),
        };
        if (clean.Name.Length is < 2 or > MaxBusinessNameLength) return TicketSettingsError.InvalidBusinessName;
        if (clean.Rfc is { } cleanRfc && !InvoiceService.IsValidRfc(cleanRfc)) return TicketSettingsError.InvalidRfc;
        if (clean.Address is { Length: > BranchService.MaxAddressLength }) return TicketSettingsError.InvalidAddress;
        if (clean.Phone is { } phone && !ContactRules.IsValidPhone(phone)) return TicketSettingsError.InvalidPhone;
        if (clean.Footer is { Length: > MaxFooterLength }) return TicketSettingsError.InvalidFooter;

        return await ChangeAsync(actorUserId, branchId, (branch, settings) =>
        {
            var before = new BusinessDetails(settings.BusinessName, settings.Rfc, branch.Address, branch.Phone, settings.Footer);
            if (before == clean) return null;
            (settings.BusinessName, settings.Rfc, settings.Footer) = (clean.Name, clean.Rfc, clean.Footer);
            (branch.Address, branch.Phone) = (clean.Address, clean.Phone);
            return new("TICKET_BUSINESS_UPDATED", before, clean);
        });
    }

    /// <summary>Replaces the logo with a PNG or JPEG of at most <see cref="MaxLogoBytes"/>; the type is read from the file itself.</summary>
    public async Task<TicketSettingsError?> SetLogoAsync(Guid actorUserId, Guid branchId, byte[] content)
    {
        if (ImageType(content) is not { } type) return TicketSettingsError.InvalidLogo;
        if (content.Length > MaxLogoBytes) return TicketSettingsError.LogoTooLarge;

        return await ChangeAsync(actorUserId, branchId, (_, settings) =>
        {
            (settings.Logo, settings.LogoContentType) = (content, type);
            return new("TICKET_LOGO_CHANGED", null, new { type, bytes = content.Length });
        });
    }

    public Task<TicketSettingsError?> RemoveLogoAsync(Guid actorUserId, Guid branchId) =>
        ChangeAsync(actorUserId, branchId, (_, settings) =>
        {
            if (settings.Logo is null) return null;
            (settings.Logo, settings.LogoContentType) = (null, null);
            return new("TICKET_LOGO_REMOVED", null, null);
        });

    public async Task<TicketSettingsError?> SavePrintersAsync(Guid actorUserId, Guid branchId, PrinterSettings printers)
    {
        var clean = printers with
        {
            TicketPrinterName = ContactRules.Optional(printers.TicketPrinterName),
            LabelPrinterName = ContactRules.Optional(printers.LabelPrinterName),
        };
        if (clean.TicketPrinterName is { Length: > MaxPrinterNameLength } || clean.LabelPrinterName is { Length: > MaxPrinterNameLength })
            return TicketSettingsError.InvalidPrinterName;

        return await ChangeAsync(actorUserId, branchId, (_, settings) =>
        {
            var before = new PrinterSettings(settings.TicketPrinter, settings.TicketPrinterName, settings.LabelPrinter, settings.LabelPrinterName);
            if (before == clean) return null;
            (settings.TicketPrinter, settings.TicketPrinterName, settings.LabelPrinter, settings.LabelPrinterName) =
                (clean.TicketPrinter, clean.TicketPrinterName, clean.LabelPrinter, clean.LabelPrinterName);
            return new("TICKET_PRINTERS_UPDATED", before, clean);
        });
    }

    public Task<TicketSettingsError?> SetPrintGarmentLabelsAsync(Guid actorUserId, Guid branchId, bool print) =>
        ChangeAsync(actorUserId, branchId, (_, settings) =>
        {
            if (settings.PrintGarmentLabels == print) return null;
            settings.PrintGarmentLabels = print;
            return new("TICKET_LABELS_UPDATED", null, new { print });
        });

    /// <summary>Adds a contract to the branch; its title is unique in the branch, its services in no other contract of the branch.</summary>
    public async Task<ContractSave> CreateContractAsync(Guid actorUserId, Guid branchId, ContractInput input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return new(null, TicketSettingsError.NotAllowed);
        if (!await db.Branches.AnyAsync(b => b.Id == branchId)) return new(null, TicketSettingsError.BranchNotFound);
        var (clean, error) = await CheckContractAsync(db, branchId, exceptId: null, input);
        if (error is not null) return new(null, error);

        var contract = new Contract
        {
            BranchId = branchId, Title = clean.Title, Body = clean.Body,
            Services = clean.ServiceLineIds.Select(id => new ContractServiceLine { ServiceLineId = id }).ToList(),
        };
        db.Contracts.Add(contract);
        db.AuditLogs.Add(AdminGuard.Audit(actor, branchId, "CONTRACT_CREATED", null, clean, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        return new(new ContractView(contract.Id, clean.Title, clean.Body, clean.ServiceLineIds.ToList()), null);
    }

    /// <summary>Changes a contract's title, text and services (same rules as creating it).</summary>
    public async Task<TicketSettingsError?> UpdateContractAsync(Guid actorUserId, Guid contractId, ContractInput input)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return TicketSettingsError.NotAllowed;
        var contract = await db.Contracts.Include(c => c.Services).SingleOrDefaultAsync(c => c.Id == contractId && c.IsActive);
        if (contract is null) return TicketSettingsError.ContractNotFound;
        var (clean, error) = await CheckContractAsync(db, contract.BranchId, contract.Id, input);
        if (error is not null) return error;

        var before = new ContractInput(contract.Title, contract.Body, contract.Services.Select(s => s.ServiceLineId).ToList());
        (contract.Title, contract.Body) = (clean.Title, clean.Body);
        // Removed services are deleted, new ones added. They are added through the DbSet: a new row put in the loaded
        // contract's list already has its Guid, so EF would take it for an existing row and try to update it.
        db.ContractServiceLines.RemoveRange(contract.Services.Where(s => !clean.ServiceLineIds.Contains(s.ServiceLineId)));
        db.ContractServiceLines.AddRange(clean.ServiceLineIds
            .Where(id => contract.Services.All(s => s.ServiceLineId != id))
            .Select(id => new ContractServiceLine { ContractId = contract.Id, ServiceLineId = id }));
        db.AuditLogs.Add(AdminGuard.Audit(actor, contract.BranchId, "CONTRACT_UPDATED", before, clean, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Deactivates a contract: it is no longer shown or printed, and its title and services are free again.</summary>
    public async Task<TicketSettingsError?> DeleteContractAsync(Guid actorUserId, Guid contractId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return TicketSettingsError.NotAllowed;
        var contract = await db.Contracts.SingleOrDefaultAsync(c => c.Id == contractId && c.IsActive);
        if (contract is null) return TicketSettingsError.ContractNotFound;

        contract.IsActive = false;
        db.AuditLogs.Add(AdminGuard.Audit(actor, contract.BranchId, "CONTRACT_DELETED", null, new { contract.Title }, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        return null;
    }

    private static TicketSettings Defaults(Guid branchId) => new() { BranchId = branchId, BusinessName = DefaultBusinessName, Footer = DefaultFooter };

    /// <summary>What a change wrote to the audit log; null when nothing changed.</summary>
    private record Change(string Action, object? Before, object? After);

    /// <summary>Checks the actor and branch, loads (or creates) the branch's settings, applies the change and audits it.</summary>
    private async Task<TicketSettingsError?> ChangeAsync(Guid actorUserId, Guid branchId, Func<Branch, TicketSettings, Change?> apply)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var actor = await AdminGuard.ActiveAdminAsync(db, actorUserId);
        if (actor is null) return TicketSettingsError.NotAllowed;
        var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId);
        if (branch is null) return TicketSettingsError.BranchNotFound;

        var settings = await db.TicketSettings.SingleOrDefaultAsync(s => s.BranchId == branchId);
        if (settings is null)
        {
            settings = Defaults(branchId);
            db.TicketSettings.Add(settings);
        }

        if (apply(branch, settings) is not { } change) return null;
        db.AuditLogs.Add(AdminGuard.Audit(actor, branchId, change.Action, change.Before, change.After, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Trims the title and text, removes repeated services and orders them; the first rule broken, if any.</summary>
    private static async Task<(ContractInput Clean, TicketSettingsError? Error)> CheckContractAsync(
        PosDbContext db, Guid branchId, Guid? exceptId, ContractInput input)
    {
        var ids = input.ServiceLineIds.Distinct().ToList();
        var services = await db.ServiceLines.AsNoTracking().Where(s => ids.Contains(s.Id) && s.IsActive)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).Select(s => s.Id).ToListAsync();
        var clean = new ContractInput(input.Title.Trim(), input.Body.ReplaceLineEndings("\n").Trim(), services);

        if (clean.Title.Length is < 3 or > MaxContractTitleLength) return (clean, TicketSettingsError.InvalidContractTitle);
        if (clean.Body.Length is 0 or > MaxContractBodyLength) return (clean, TicketSettingsError.InvalidContractBody);
        if (services.Count != ids.Count) return (clean, TicketSettingsError.ServiceNotFound);

        var title = clean.Title.ToLower();
        if (await db.Contracts.AnyAsync(c => c.BranchId == branchId && c.IsActive && c.Id != exceptId && c.Title.ToLower() == title))
            return (clean, TicketSettingsError.DuplicateContractTitle);
        if (await db.ContractServiceLines.AnyAsync(s => s.IsActive && ids.Contains(s.ServiceLineId)
                && s.Contract!.BranchId == branchId && s.Contract.IsActive && s.ContractId != exceptId))
            return (clean, TicketSettingsError.ServiceInOtherContract);
        return (clean, null);
    }

    /// <summary>The content type from the file's first bytes (its "magic number"), not from its name: PNG or JPEG only.</summary>
    private static string? ImageType(byte[] content) => content switch
    {
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "image/png",
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        _ => null,
    };
}
