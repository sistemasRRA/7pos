# Real catalog (2026 price lists)

## What it does
Loads Marketing's 2026 price lists into the POS and sells them the way the client works: products belong to a **service line** (Tintorería, Planchado, 7PLUS…), and the extras are **groups** shown **in the step order** of the lists (1 Tamaño, 2 Textil, 3 Suciedad, 4 Relleno, 5 Espesor, 6 Almidón, 7 Extra, 8 Urgente), one option or none per group. Each branch sells each of its services from a list (A, AA, B, C), usually the one of the **area where it is located**, set per branch and service ([ADR 0020](../decisions/0020-price-list-per-branch-service.md)). AA, B and C are list A +$10, −$10 and −$20 ([ADR 0016](../decisions/0016-price-lists-follow-list-a.md)).

Source: [client answers, third round](../specs/2026-11-26-modifier-groups-and-full-list-a.md) and the transcribed CSVs in [docs/specs](../specs/README.md).

## Rules

**Model** ([ADR 0014](../decisions/0014-service-lines-and-modifier-groups.md), [ADR 0018](../decisions/0018-shared-modifiers.md))
1. Each product belongs to one **service line**. The same garment can be in several lines at different prices (CAMISA: Tintorería $89, Planchado $49).
2. A **modifier group** (Categoría) is shared by every line and has one step number (`SortOrder`). Its options are `Modifier` rows, also shared; each option lists the lines it **applies to** (`ModifierServiceLine`).
3. A product offers **only the options assigned to it** (`ProductModifier`), and only options that apply to its line. A group with no assigned option is never asked for that product.

**Capture** (`TicketService`, `GarmentCapture`)
4. The wizard shows **all the product's groups at once**, in step order, so the cashier picks the options they need without going question by question (developer's decision, 2026-12-04). Each group starts on **"Ninguno"** and takes **one option at most**: tapping another option replaces it. The price updates as they pick.
5. A garment with two options of the same group is refused (`MoreThanOneOptionPerGroup`).
6. Every percentage is of the list price ([ADR 0012](../decisions/0012-percentage-modifiers-on-list-price.md)): an EDREDON at $235, Mediano (15%) and Urgente (50%) costs $235 + $35.25 + $117.50 = $387.75.

**Import** (`CatalogImporter`)
7. Only an active Marketing user can import. Each import is audited as `CATALOG_IMPORTED` with what was added and skipped.
8. Lines, groups, options, categories and products are matched by name and created only if missing. A new group takes the step number of the row that brings it; each line that lists an option is added to its "Aplica a". An option listed with another value in another line keeps its first value and is reported. A price row is added only if list A has no price for that product or a different one, so importing twice adds nothing.
9. Every product gets all the options that apply to its line, **except the bed sizes (Matrimonial, Queen / King), which only "Ropa de cama y blancos" gets** (client rule).
10. Rows with a $0 price and repeated products are skipped and reported. Only the `list_a` column is stored; a `list_aa`, `list_b` or `list_c` value that does not follow the rule is reported and ignored. The importer makes sure Lista A, AA, B and C exist with their tier.
11. `Import2026Async` loads the lines whose data is ready: **Tintorería, Planchado and 7PLUS** (136 products, 8 groups, 21 options, 136 prices). It skips 3 rows: the two "Política de calidad" items ($0) and the second Planchado SUDADERA ($79).

**Areas** (`PriceListService.AssignBranchListAsync`)
12. Only Admin and Mercadotecnia set a branch's services and lists ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)), and the only screen for it is **Operación › Sucursales**, which is Admin only (the Precios section was removed on 2026-12-17). Changes are audited as `BRANCH_SERVICES_CHANGED` with the old and new services (before ADR 0020: `BRANCH_PRICE_LIST_CHANGED`).

## Edge cases
- **Branches on lists AA, B or C** sell every line: Planchado and 7PLUS, which the PDFs price only in list A, follow the rule too (client, 2026-12-10).
- **Sample data:** development databases load the 2026 catalog and put every branch on Lista A. The first sample catalog ("Camisa de vestir"…, line "General", "Lista General") is deactivated, never deleted.
- **Older databases:** the migration moves existing products to a "General" line and turns each old extra into a group with one option. The `SharedModifiers` migration then merges each line's copies by group and option name ([ADR 0018](../decisions/0018-shared-modifiers.md)).
- Tickets already created keep their frozen prices and extras.

## Code
- Model: [`ServiceLine`](../../src/SevenPos.Core/Catalog/ServiceLine.cs), [`ModifierGroup`](../../src/SevenPos.Core/Catalog/ModifierGroup.cs), [`Modifier`](../../src/SevenPos.Core/Catalog/Modifier.cs), [`ModifierServiceLine`](../../src/SevenPos.Core/Catalog/ModifierServiceLine.cs), [`ProductModifier`](../../src/SevenPos.Core/Catalog/ProductModifier.cs)
- Rules: [`CatalogImporter`](../../src/SevenPos.Core/Catalog/CatalogImporter.cs), [`TicketService`](../../src/SevenPos.Core/Tickets/TicketService.cs), [`PriceListService`](../../src/SevenPos.Core/Catalog/PriceListService.cs)
- Tests: [`CatalogImporterTests`](../../tests/SevenPos.Core.Tests/CatalogImporterTests.cs), [`TicketServiceTests`](../../tests/SevenPos.Core.Tests/TicketServiceTests.cs), [`PriceListServiceTests`](../../tests/SevenPos.Core.Tests/PriceListServiceTests.cs), [`DatabaseTests`](../../tests/SevenPos.Core.Tests/DatabaseTests.cs)
- Screens: [`ProductPicker`](../../src/SevenPos.UI/Tickets/ProductPicker.razor), [`GarmentCapture`](../../src/SevenPos.UI/Tickets/GarmentCapture.razor), [`TicketWizard.razor`](../../src/SevenPos.UI/Tickets/TicketWizard.razor), [`BranchCatalog.razor`](../../src/SevenPos.UI/Catalog/BranchCatalog.razor), [`Prices.razor`](../../src/SevenPos.UI/Catalog/Prices.razor)

## Not built yet
- **Sastrería and 7shoes** (waiting for the client, see below). **Lavandería** is sold by the kilo since 2026-12-17 ([pricing](pricing.md), rule 8). Its price and minimum changed after the PDF, so the importer doesn't read it: the sample data creates it, and a real database gets it from Admin › Servicios and Productos.
- Services, products, modifiers and which options each product offers are edited in [catalog admin](catalog-admin.md).
- Importing a new price list file from the app (today the 2026 lists load as sample data in Development only).
- Real branches in production: they need their services and lists (Operación › Sucursales) and their code set.

## Open questions (on hold)
See the [third round](../specs/2026-11-26-modifier-groups-and-full-list-a.md#questions-found-in-the-full-list-on-hold): which groups each product really gets (today: all of its line), Sastrería "jr 205%", the duplicated SUDADERA, 7shoes charges, Lavandería by the kilo, and which branch uses which list. (Prices of Planchado and 7PLUS in AA, B and C: answered, they follow the rule.)
