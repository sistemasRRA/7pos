# Control prendas (garment status)

## What it does
The **Control prendas** page is where the branch moves each garment through its process: **Recepción → Lavado → Armado**. Armado means the garment is ready to hand over ("Lista para entregar"). A search card finds a garment by its label (marcador), scanned or typed, and the table "Prendas en proceso" lists the garments with one button per step.

Source: the developer's reference screens and notes ([2026-12-11](../specs/2026-12-11-control-prendas.md)).

## Rules (`GarmentControlService`)
1. **The list:** the garments of the **user's branch** that are **not delivered**, from tickets that are **not cancelled**, newest ticket first, then by label. **10 per page** ([paging](../design.md#shared-components)); the cards still count all. A new search goes back to page 1.
2. **Search by marcador:** the label as scanned or typed, ignoring case and spaces at the ends. A part of the label also matches (for example the end "000042-03").
3. **Cards:** how many garments are in Recepción, Lavado and Armado.
4. **The steps**, one garment at a time:

   | Status (screen) | Code | Forward (button) | Back (↻) |
   |---|---|---|---|
   | Recepción | `Dirty` | → Lavado | — |
   | Lavado | `Washed` | → Armado (asks for the check "Confirmo que la prenda está lista para entregar") | → Recepción |
   | Armado | `Assembled` | — (next is the delivery) | → Lavado |

   A garment in another status (En tránsito, Planchado) can't be moved from this page.
5. **Every change is saved as its own row** in `garment_status_changes`: the garment, its ticket, the user, the time, the status before and after, and whether it was a step back. The garment's current status is updated in the same transaction.
6. **Two people at once:** the screen sends the status it showed. If the garment changed in the meantime (someone else moved it), nothing is saved and the screen says so and reloads. The ticket and then the garment are locked (`SELECT … FOR UPDATE`) while it changes, so two garments of the same ticket moved at once still leave the right ticket status.
7. Only active branch staff (Cashier, Manager, Admin), and only garments of their own branch. Marketing can't.
8. **The ticket's status follows its garments**, in the same transaction: all in Recepción → Recibido; all Armado → Listo para entregar; any other mix → En proceso. A delivered or cancelled ticket keeps its status.

## Code
- Rules: [`GarmentControlService`](../../src/SevenPos.Core/Tickets/GarmentControlService.cs), [`GarmentStatusChange`](../../src/SevenPos.Core/Tickets/GarmentStatusChange.cs)
- Tests: [`GarmentControlServiceTests`](../../tests/SevenPos.Core.Tests/GarmentControlServiceTests.cs)
- Screen: [`GarmentControl.razor`](../../src/SevenPos.UI/Tickets/GarmentControl.razor) (`/garments`)

## Not built yet
- Showing a garment's history on screen (the rows are saved).

## Open questions
1. ⏸ When does a garment enter Control prendas: when its ticket is fully paid, or as soon as the ticket is created? (We show all.)
2. ⏸ Who may step a garment back (↻): any branch staff, as built, or only the manager?
