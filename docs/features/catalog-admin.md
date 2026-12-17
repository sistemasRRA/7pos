# Catalog admin (Servicios, Productos and Modificadores)

## What it does
Admin and Mercadotecnia manage the catalog from the **Admin** group of the side menu:
- **Servicios** (`/admin/services`): the service lines (Tintorería, Planchado, 7PLUS…) with how many products each has. They can create, edit and deactivate them in a pop-up.
- **Productos** (`/admin/products`): every product with its service, group and list A price. They can search by name, filter by service and group, and create, edit or deactivate products in a pop-up. The pop-up also ticks **which modifiers the product offers**.
- **Modificadores** (`/admin/modifiers`): the extras (Mediano +15%, Lino +15%, Urgente +50%…), **shared by every service** ([ADR 0018](../decisions/0018-shared-modifiers.md)). Each has a category (its step in Nueva venta), a charge and the services it applies to ("Aplica a"). They can create, edit and deactivate them, and create categories.

Texturas come in the next branch ([spec](../specs/2026-12-11-catalog-admin.md)).

Source: the developer's reference screens and notes ([spec](../specs/2026-12-11-catalog-admin.md)); who edits: [ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md).

## Rules

**Who** (`CatalogEditors`)
1. Only active **Admin** and **Mercadotecnia** users change the catalog ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)). The role is read from the database on every change. Branch staff see only the read-only **Catálogo**.
2. Every change is written to the audit log: `SERVICE_CREATED`, `SERVICE_UPDATED`, `SERVICE_DEACTIVATED`, `PRODUCT_CREATED`, `PRODUCT_UPDATED`, `PRODUCT_DEACTIVATED`, `PRICE_CHANGED`, `MODIFIER_CATEGORY_CREATED`, `MODIFIER_CREATED`, `MODIFIER_UPDATED` and `MODIFIER_DEACTIVATED`.
3. Names are required (spaces trimmed, at most 100 characters) and compared ignoring upper and lower case. A deactivated record's name can be used again: the database's unique names count only active rows. Nothing is deleted.

**Servicios** (`CatalogAdminService`)
4. The list shows the active services in their order, with their count of active products.
5. A name can't repeat another active service's name. A new service goes at the end of the order.
   The pop-up also sets the **Entrega máxima**, the latest promise in days: 3 (72 hours) unless it is changed, up to 90 ([delivery promise](delivery-promise.md)).
6. **Desactivar** works only for a service with no active products.

**Productos** (`CatalogAdminService`)
7. The list shows the active products by service order and name, with the **list A price** in effect. "n de m" shows how many match out of all active products.
8. **Buscar** matches part of the name, ignoring case; `%` and `_` match literally. Servicio and Grupo filter the list. Servicios opens Productos already filtered by a service.
9. The pop-up asks for **Nombre**, **Servicio**, **Grupo** (the product's category: Prendas, Hogar…) and **Precio Lista A**. The name can't repeat an active product **of the same service**; the same garment can be in another service (CAMISA in Tintorería and in Planchado).
10. The price must be above $0 with at most 2 decimals, and above $20 so that Lista C (−$20) stays positive ([ADR 0016](../decisions/0016-price-lists-follow-list-a.md)). AA, B and C follow it. **Se cobra por kilo** makes it a price per kilo, with a minimum of 1 to 100 kilos ([pricing](pricing.md), rule 8).
11. **Modificadores** in the pop-up shows the options that apply to the chosen service, by category in step order, with "Todos" / "Ninguno" per category. The product offers exactly the ticked ones; an option of another service is refused.
12. A **new product** starts with every option of its service ticked, except the bed sizes, which only "Ropa de cama y blancos" gets: the importer's rule ([real catalog](real-catalog.md), rule 9). Changing its service or group ticks that service's and group's defaults again.
13. **Editing** a product starts with what it offers today. Moving it to **another service** ticks the new service's defaults; options shared by both services stay.
14. **Editing** the price adds a new price row from now, so the history stays (Precios › Historial). Saving the same price adds nothing.
15. **Desactivar** takes the product out of the list and out of what branches sell. Old tickets keep it.

**Modificadores** (`ModifierAdminService`, [ADR 0018](../decisions/0018-shared-modifiers.md))
16. One option exists once, for every service it **applies to** (Lino +15% for Tintorería and Planchado). Its **category** (Tamaño, Textil…) is its step: Nueva venta asks the categories in that order, in every service.
17. The list shows the active options by step, with category, type, value, "Aplica a" and how many active products offer each. **Buscar**, Categoría and Servicio filter it.
18. The name can't repeat another active option **of the same category** (Seda is in Textil and in Relleno).
19. **Porcentaje** is of the garment's list price, above 0% and up to 100% ([ADR 0012](../decisions/0012-percentage-modifiers-on-list-price.md)). **Cantidad fija** is in pesos, above $0 and up to $10,000. Both take at most 2 decimals.
20. **Aplica a** needs at least one active service.
21. A **new option** is offered by no product until it is ticked in Productos, unless **"Ofrecerlo en todos los productos de…"** is ticked: then every active product of its services offers it (bed sizes only bed items).
22. **Editing** the value or type charges it from the next sale, in every service it applies to. Garments already sold keep the charge they paid.
23. Taking a service out of "Aplica a" takes the option off that service's products. Adding a service, with "Ofrecerlo…" ticked, gives it to that service's active products.
24. **Desactivar** takes the option out of the list and out of Nueva venta for every product. Old tickets keep it.
25. **Nueva categoría** (in the modifier pop-up) creates a category, asked **last** in Nueva venta. Its name can't repeat an active category.

## Edge cases
- **Moving shared copies into one (migration `SharedModifiers`):** each service had its own copy of every option. The migration keeps one per category and name, moves product offers and sold garments to it, and records the services each copy belonged to as "Aplica a". Every product offers the same options at the same values as before. Tintorería's step order becomes the shared one; Planchado and 7PLUS already asked in that relative order, so Nueva venta asks the same questions in the same order.
- The migration can't be undone automatically (`Down` refuses): going back means restoring a backup.

## Code
- Rules: [`CatalogAdminService`](../../src/SevenPos.Core/Catalog/CatalogAdminService.cs), [`ModifierAdminService`](../../src/SevenPos.Core/Catalog/ModifierAdminService.cs), [`CatalogEditors`](../../src/SevenPos.Core/Catalog/CatalogEditors.cs) (who edits, also used by `PriceListService`)
- Model: [`ModifierServiceLine`](../../src/SevenPos.Core/Catalog/ModifierServiceLine.cs) ("Aplica a"); [`ModifierGroup`](../../src/SevenPos.Core/Catalog/ModifierGroup.cs) no longer belongs to a service
- Tests: [`CatalogAdminServiceTests`](../../tests/SevenPos.Core.Tests/CatalogAdminServiceTests.cs), [`ModifierAdminServiceTests`](../../tests/SevenPos.Core.Tests/ModifierAdminServiceTests.cs), [`CatalogImporterTests`](../../tests/SevenPos.Core.Tests/CatalogImporterTests.cs), [`PriceListServiceTests`](../../tests/SevenPos.Core.Tests/PriceListServiceTests.cs) (Admin sets prices)
- Screens: [`ServiceAdmin.razor`](../../src/SevenPos.UI/Catalog/ServiceAdmin.razor), [`ProductAdmin.razor`](../../src/SevenPos.UI/Catalog/ProductAdmin.razor), [`ModifierAdmin.razor`](../../src/SevenPos.UI/Catalog/ModifierAdmin.razor), [`CatalogMessages`](../../src/SevenPos.UI/Catalog/CatalogMessages.cs)
- Migrations: `CatalogNamesUniqueAmongActive`, `SharedModifiers`

## Not built yet
- **Texturas** (branch `feature/textures`).
- Renaming, reordering or deactivating **categories** of modifiers, and creating or editing product **groups**: the pop-ups choose existing ones.
- Reordering services or options, reactivating a deactivated record, and the **ID** codes of the reference.

## Open questions
See the [spec](../specs/2026-12-11-catalog-admin.md#questions-for-the-client-spanish-ready-to-send): Admin editing the catalog (ADR 0017), one step order for every service (7shoes differs), ID codes, and textures per garment.
