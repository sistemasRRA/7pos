# Entregas (tickets to hand over)

## What it does
The **Entregas** page lists the branch's tickets that are **ready to hand over**: every garment is Armado in [Control prendas](garment-control.md), so the ticket is "Listo para entregar". The flow is Control prendas up to Armado, then Entregas. It has four cards at the top and the same search box as Consultar tickets. **"Entregar"** opens the **Confirmar entrega** dialog, which hands a paid ticket over.

Source: the developer's reference screens (2026-12-04, and 2026-12-11 for the confirmation, [notes](../specs/2026-12-11-control-prendas.md)).

## Rules

**The list** (`TicketService.ListForDeliveryAsync`)
1. Only the tickets of the **user's branch** that are **Listo para entregar** (every garment Armado), newest first. Tickets in Recibido or En proceso stay in Control prendas until they are ready ([developer's decision, 2026-12-11](../specs/2026-12-11-control-prendas.md)).
2. The search: folio or order number, customer (name or phone), Desde and Hasta ([how each field matches](tickets.md#rules)). It starts **without dates**, so an old ticket that was never picked up still shows.
3. The cards count the tickets of the search:
   - **Listos para entregar:** how many
   - **Con saldo:** how many still owe money (they are collected first)
   - **Pagados:** how many can be handed over now
   - **Prendas:** how many garments
4. **10 per page** ([paging](../design.md#shared-components)), like Consulta de tickets; a new search goes back to page 1.
5. Only active branch staff (Cashier, Manager, Admin); Marketing can't.

**The dialog** (`DeliveryDialog`)
6. Shows the ticket, customer, number of garments, how many are Armado, and the balance.
7. **Nombre de quien recibe** starts with the customer's name; someone else may come for the garments.
8. A ticket that **still owes** shows a warning (nothing is handed over until it is paid, [answers](../specs/2026-11-28-advance-and-receivables.md)) and a **Cobrar $X** button that opens it in Cobrar.
9. A ticket whose garments are **not all Armado** shows how many are missing and a link to Control prendas. With the list above this only happens when someone stepped a garment back after the list loaded.
10. **Confirmar entrega** is enabled only when the ticket is ready and paid, the name is filled in, and the check **"El cliente confirma que recibe sus prendas"** is marked.

**Confirming** (`DeliveryService.DeliverAsync`)
11. Refused when the ticket is not the user's branch, is cancelled or already delivered, still owes money, has a garment that is not Armado, or the receiver's name is empty (at most 200 characters).
12. The ticket becomes **Entregado** with who received it, who handed it over and when. Every garment becomes **Entregado**, with a history row each (Armado → Entregado). Entregado is the final status for now.
13. The ticket is locked (`SELECT … FOR UPDATE`) while it is delivered: two people confirming at once deliver it once; a payment or a garment change waits for it.
14. A delivered ticket leaves the list right away; its garments show in [Inventario prendas › Entregadas](garment-inventory.md). An empty list says that tickets show up once all their garments are Armado, with a link to Control prendas.

## Code
- Rules: [`TicketService.ListForDeliveryAsync`](../../src/SevenPos.Core/Tickets/TicketService.cs), [`DeliveryService`](../../src/SevenPos.Core/Tickets/DeliveryService.cs)
- Tests: [`TicketServiceTests`](../../tests/SevenPos.Core.Tests/TicketServiceTests.cs) (section "Deliveries list"), [`DeliveryServiceTests`](../../tests/SevenPos.Core.Tests/DeliveryServiceTests.cs)
- Screens: [`Deliveries.razor`](../../src/SevenPos.UI/Tickets/Deliveries.razor) (`/deliveries`), [`DeliveryDialog`](../../src/SevenPos.UI/Tickets/DeliveryDialog.razor); "Ver" reuses `TicketDialog`

## Not built yet
- A signature (`SignatureUrl` exists on the ticket) and printing a delivery receipt.
- Partial delivery: not allowed; the whole ticket is handed over at once.

## Open questions
1. ⏸ Is the receiver's name enough, or is a signature needed?
2. ⏸ What comes after Entregado, if anything ([question 2b](../specs/2026-12-11-control-prendas.md#questions-for-the-client-spanish-ready-to-send))?
