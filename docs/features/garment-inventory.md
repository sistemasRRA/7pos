# Inventario de prendas (garments in the branch)

## What it does
The **Inventario** page has two tabs:
- **En sucursal** (`/inventory`): the garments still in the branch: four cards by stage, a **summary by service and garment**, and the **detail by label** (marcador).
- **Entregadas** (`/inventory/delivered`): the garments already handed over with [Confirmar entrega](deliveries.md), by delivery date, with who received and who handed over each one.

Tapping a garment in either tab opens its ticket.

Source: the developer's reference screen (2026-12-04). The developer asked only for the tables for now; "Generar reporte" and choosing another branch are not built.

## Rules (`GarmentInventoryService.GetAsync`)
1. Only garments of the **user's branch**, from tickets that are **not cancelled**, and **not delivered**.
2. Garment statuses are grouped in three stages:

   | Stage (screen) | Garment statuses |
   |---|---|
   | Recepcionadas sin iniciar ("Recepción") | Dirty |
   | En proceso | InTransit, Washed, Ironed |
   | Por entregar | Assembled |

3. **Cards:** Prendas en sucursal (all three stages), and one per stage.
4. **Resumen por servicio y prenda:** one line per service line and product, with its count per stage and the total, in the service lines' order.
5. **Detalle por marcador:** each garment with its label, ticket folio, ticket date, customer, service, product and status; newest ticket first. **10 per page** ([paging](../design.md#shared-components)); the cards and the summary still count all. The summary table is also paged, 10 lines per page. A filter change goes back to page 1.
6. **Filters**, applied as soon as they change: Desde / Hasta (the **ticket's** date, calendar days in Mexico City), Servicio, Estatus operativo (a stage). Everything on the page follows the filters. The default and **Limpiar filtros** is from the 1st of the month to today.
7. Only active branch staff (Cashier, Manager, Admin); Marketing can't.

## Rules for Entregadas (`GarmentInventoryService.GetDeliveredAsync`)
8. Only **delivered** garments (status Entregado) of delivered tickets of the **user's branch**.
9. **Cards:** Prendas entregadas and Tickets entregados, for the filters.
10. **The table:** marcador, ticket, customer, service, product, when it was delivered, who received it (the name typed in Confirmar entrega) and who handed it over (the user); newest delivery first. **10 per page** ([paging](../design.md#shared-components)); the cards still count all. A filter change goes back to page 1.
11. **Filters**, applied as soon as they change: Desde / Hasta of the **delivery** date (not the ticket's, calendar days in Mexico City) and Servicio. The default and **Limpiar filtros** is from the 1st of the month to today.
12. Only active branch staff, like the En sucursal tab ([developer's decision, 2026-12-11](../specs/2026-12-11-control-prendas.md)).

## Where the statuses change
Garments move in [Control prendas](garment-control.md): Recepción → Lavado → Armado, then Entregado with Confirmar entrega in [Entregas](deliveries.md), which moves them to the Entregadas tab. So today a garment is in Recepcionadas sin iniciar, En proceso (Lavado) or Por entregar (Armado). En tránsito and Planchado are not used by that flow. The garment status `Assembled` reads "Armado" on screen.

## Code
- Rules: [`GarmentInventoryService`](../../src/SevenPos.Core/Tickets/GarmentInventoryService.cs)
- Tests: [`GarmentInventoryServiceTests`](../../tests/SevenPos.Core.Tests/GarmentInventoryServiceTests.cs)
- Screens: [`Inventory.razor`](../../src/SevenPos.UI/Tickets/Inventory.razor) (`/inventory`), [`InventoryDelivered.razor`](../../src/SevenPos.UI/Tickets/InventoryDelivered.razor) (`/inventory/delivered`), the tabs in [`InventoryTabs`](../../src/SevenPos.UI/Tickets/InventoryTabs.razor). It isn't called `GarmentInventory` because that would hide the Core record of the same name.

## Not built yet
- **Generar reporte** (a file of the inventory) and the **branch selector** (seeing another branch's inventory).
- "Prendas con retraso": needs a promised date, which tickets don't have yet.

## Open questions
1. Are the three stages right? Where does "En tránsito" (to the plant) belong: En proceso, as assumed?
2. Who can see other branches' inventory (the branch selector in the reference screen)?
