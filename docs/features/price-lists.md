# Price lists

## What it does
Mercadotecnia and Admin set the price of every product in **Lista A** ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)), here or in the product pop-up of [Productos](catalog-admin.md). The other lists follow it by a fixed amount: **Lista AA +$10, Lista B −$10, Lista C −$20** ([ADR 0016](../decisions/0016-price-lists-follow-list-a.md)). Each branch sells **each of its services from one list** ([ADR 0020](../decisions/0020-price-list-per-branch-service.md)), so branches in different zones charge different prices. Branch staff can never create items or type a price ([ADR 0011](../decisions/0011-only-marketing-controls-catalog-and-prices.md), [0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)). All prices include IVA ([ADR 0010](../decisions/0010-prices-include-iva.md)).

## Rules

**What a branch sells** (`PriceListService.GetBranchCatalogAsync`)
1. Only **active products of the services the branch offers** that have a price in **that service's list** in the branch. Anything else is not offered, and the ticket server refuses it.
2. The price is the **latest one already in effect**. A price scheduled for a future date applies only once that moment arrives.
3. Each branch sees, for each service, the prices of the list it chose for that service.
4. A branch without services sells nothing, and the catalog asks staff to contact Marketing.

**Lists that follow list A** (`PriceTiers`, ADR 0016)
5. Each list has a **tier**: A, AA, B or C. Only one active list per tier (unique index).
6. **Only list A stores prices.** In AA, B and C a product costs the list A price **+$10, −$10 or −$20**. Example: $50 in A is $60 in AA, $40 in B, $30 in C.
7. The same applies to **scheduled prices and to the history**: a list A change scheduled for Monday changes the four lists on Monday.
8. Prices stored in AA, B or C by an older version are ignored (the migration deletes them).

**Changing prices** (`PriceListService.SetPriceAsync`)
9. Only an **active Admin or Marketing user** may change a price ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)). The role is read from the database on every change, never trusted from the screen.
10. A change **adds a new row** and never edits one ([ADR 0007](../decisions/0007-store-facts-derive-totals.md)). The full history stays, newest first, with who set each price.
11. A price must be greater than 0, in whole cents, and **more than $20**, so list C stays above $0 (`PriceTooLow`).
12. Prices are changed **only in list A**. A change in AA, B or C is refused (`DerivedList`); the Precios page shows those lists read-only, with their rule and history.
13. A price can start **now or on a future date**, never in the past. On the screen, a future day starts at 00:00 Mexico City time.
14. Every change is written to the audit log as `PRICE_CHANGED`, with the old and new price (list, product, price, start date) as JSON.

**IVA breakdown** (`TaxCalculator.Breakdown`, ADR 0010)
15. `Subtotal = round(Total / 1.16, 2)`, `IVA = Total − Subtotal`. Subtotal + IVA always equals the total; a test checks every amount from $0.01 to $2,000.00.

## Edge cases
- `Product.BasePrice` is now only a **reference** (ER rev. 2). The POS always sells at the list price.
- Percentage extras (Almidón, Urgente…) apply to the branch's list price, so they follow the list. A fixed-amount extra costs the same in every list (question for the client).
- If there is no active list A, the other lists have no prices and their branches sell nothing.
- Two price changes for the same product at the exact same instant would violate the unique index. This is practically impossible from the screen.
- Sample data: development databases load Marketing's 2026 lists (A, AA, B, C) and give every branch every active service from Lista A, plus a Marketing user "Mercadotecnia" with PIN 5678 ([real catalog](real-catalog.md)). Sample data is **never** loaded in production.

## Code
- Rules: [`PriceListService`](../../src/SevenPos.Core/Catalog/PriceListService.cs), [`TaxCalculator`](../../src/SevenPos.Core/Catalog/TaxCalculator.cs)
- Model: [`PriceList`](../../src/SevenPos.Core/Catalog/PriceList.cs) (with `Tier`), [`PriceTier`](../../src/SevenPos.Core/Catalog/PriceTier.cs), [`PriceListItem`](../../src/SevenPos.Core/Catalog/PriceListItem.cs), `Branch.PriceListId`, `UserRole.Marketing`
- Tests: [`PriceListServiceTests`](../../tests/SevenPos.Core.Tests/PriceListServiceTests.cs), [`TaxCalculatorTests`](../../tests/SevenPos.Core.Tests/TaxCalculatorTests.cs)
- Screens: [`BranchCatalog.razor`](../../src/SevenPos.UI/Catalog/BranchCatalog.razor) (branch prices with IVA), [`Prices.razor`](../../src/SevenPos.UI/Catalog/Prices.razor) (Admin and Mercadotecnia)

## Not built yet
- Creating or renaming price lists. A branch's services and lists are set in Operación › Sucursales (Admin); Precios no longer shows them ([developer's decision, 2026-12-17](../specs/2026-12-17-promise-laundry-menu.md)).
- Creating and deactivating products: built in [catalog admin](catalog-admin.md).

## Open questions
- IVA details still to confirm: the rounding method above, per-ticket breakdown, any 8% border-zone branch, CFDI invoicing.
- Should fixed-amount extras change per list? Is any list A price $20 or less? ([questions, 2026-12-10](../specs/2026-12-10-price-list-rule.md))
