# Catalog admin (Servicios and Productos)

## What it does
Admin and Mercadotecnia manage the catalog from the **Admin** group of the side menu:
- **Servicios** (`/admin/services`): the service lines (Tintorería, Planchado, 7PLUS…) with how many products each has. They can create, rename and deactivate them in a pop-up.
- **Productos** (`/admin/products`): every product with its service, group and list A price. They can search by name, filter by service and group, and create, edit or deactivate products in a pop-up.

Modificadores and Texturas come in the next branches ([spec](../specs/2026-12-11-catalog-admin.md)).

Source: the developer's reference screens and notes ([spec](../specs/2026-12-11-catalog-admin.md)); who edits: [ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md).

## Rules (`CatalogAdminService`)

**Who**
1. Only active **Admin** and **Mercadotecnia** users change the catalog ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)). The role is read from the database on every change. Branch staff see only the read-only **Catálogo**.
2. Every change is written to the audit log: `SERVICE_CREATED`, `SERVICE_UPDATED`, `SERVICE_DEACTIVATED`, `PRODUCT_CREATED`, `PRODUCT_UPDATED`, `PRODUCT_DEACTIVATED`, and `PRICE_CHANGED` for a price.

**Servicios**
3. The list shows the active services in their order, with their count of active products.
4. A name is required (spaces trimmed, at most 100 characters) and can't repeat another active service's name, ignoring upper and lower case.
5. A new service goes at the end of the order.
6. **Desactivar** works only for a service with no active products. Nothing is deleted.

**Productos**
7. The list shows the active products by service order and name, with the **list A price** in effect. "n de m" shows how many match out of all active products.
8. **Buscar** matches part of the name, ignoring case; `%` and `_` match literally. Servicio and Grupo filter the list. Servicios opens Productos already filtered by a service.
9. The pop-up asks for **Nombre**, **Servicio**, **Grupo** (the product's category: Prendas, Hogar…) and **Precio Lista A**. The name can't repeat an active product **of the same service**; the same garment can be in another service (CAMISA in Tintorería and in Planchado).
10. The price must be above $0 with at most 2 decimals, and above $20 so that Lista C (−$20) stays positive ([ADR 0016](../decisions/0016-price-lists-follow-list-a.md)). AA, B and C follow it.
11. A **new product** gets its list A price and offers the modifiers of its service, except the bed sizes, which only "Ropa de cama y blancos" gets. That is the importer's rule ([real catalog](real-catalog.md), rule 9).
12. **Editing** the price adds a new price row from now, so the history stays (Precios › Historial). Saving the same price adds nothing.
13. Moving a product to **another service** swaps its modifiers for the new service's.
14. **Desactivar** takes the product out of the list and out of what branches sell. Old tickets keep it.
15. A deactivated service's or product's name can be used again: the database's unique names count only active rows.

## Code
- Rules: [`CatalogAdminService`](../../src/SevenPos.Core/Catalog/CatalogAdminService.cs), [`CatalogEditors`](../../src/SevenPos.Core/Catalog/CatalogEditors.cs) (who edits, also used by `PriceListService`)
- Tests: [`CatalogAdminServiceTests`](../../tests/SevenPos.Core.Tests/CatalogAdminServiceTests.cs), [`PriceListServiceTests`](../../tests/SevenPos.Core.Tests/PriceListServiceTests.cs) (Admin sets prices)
- Screens: [`ServiceAdmin.razor`](../../src/SevenPos.UI/Catalog/ServiceAdmin.razor), [`ProductAdmin.razor`](../../src/SevenPos.UI/Catalog/ProductAdmin.razor), [`CatalogMessages`](../../src/SevenPos.UI/Catalog/CatalogMessages.cs)
- Migration: `CatalogNamesUniqueAmongActive`

## Not built yet
- **Modificadores** and choosing a product's modifiers (branch `feature/shared-modifiers`), and **Texturas** (branch `feature/textures`).
- Creating or editing **groups** (categories): the pop-up chooses one of the existing groups.
- Reordering services, reactivating a deactivated service or product, and the **ID** codes of the reference.

## Open questions
See the [spec](../specs/2026-12-11-catalog-admin.md#questions-for-the-client-spanish-ready-to-send): Admin editing the catalog (ADR 0017), the step order of shared modifiers, ID codes, and textures per garment.
