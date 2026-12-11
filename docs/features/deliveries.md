# Entregas (tickets to hand over)

## What it does
The **Entregas** page lists the branch's tickets that are still to be handed over, with four cards at the top and the same search box as Consultar tickets. **"Entregar"** opens the **Confirmar entrega** dialog. Confirming the delivery is **not built yet**: it is the next step after [Control prendas](garment-control.md), which marks each garment as Armado (ready).

Source: the developer's reference screens (2026-12-04).

## Rules

**The list** (`TicketService.ListForDeliveryAsync`)
1. Only the tickets of the **user's branch** that are **neither delivered nor cancelled**, newest first.
2. The search: folio or order number, customer (name or phone), Desde and Hasta ([how each field matches](tickets.md#rules)). It starts **without dates**, so an old ticket that was never picked up still shows.
3. The cards count the tickets of the search:
   - **Por entregar:** how many
   - **Con saldo:** how many still owe money
   - **Listos:** how many are "Listo para entregar". Today this is always 0: Control prendas changes the garments, and whether the ticket follows them is an [open question](../specs/2026-12-11-control-prendas.md#questions-for-the-client-spanish-ready-to-send).
   - **Prendas:** how many garments
4. At most 500 rows, like Consulta de tickets.
5. Only active branch staff (Cashier, Manager, Admin); Marketing can't.

**The dialog** (`DeliveryDialog`)
6. Shows the ticket, customer, number of garments and balance.
7. **Nombre de quien recibe** starts with the customer's name; someone else may come for the garments.
8. A ticket that **still owes** shows a warning (nothing is handed over until it is paid, [answers](../specs/2026-11-28-advance-and-receivables.md)) and a **Cobrar $X** button that opens it in Cobrar.
9. **Confirmar entrega** is shown but disabled, with a note that it is on hold.

## Code
- Rules: [`TicketService.ListForDeliveryAsync`](../../src/SevenPos.Core/Tickets/TicketService.cs)
- Tests: [`TicketServiceTests`](../../tests/SevenPos.Core.Tests/TicketServiceTests.cs) (section "Deliveries list")
- Screens: [`Deliveries.razor`](../../src/SevenPos.UI/Tickets/Deliveries.razor) (`/deliveries`), [`DeliveryDialog`](../../src/SevenPos.UI/Tickets/DeliveryDialog.razor); "Ver" reuses `TicketDialog`

## Not built yet
- **Confirming the delivery** (⏸): saving who received it, marking the ticket and its garments as delivered, refusing a ticket that still owes. When it is built, it needs a migration for the receiver's name and the delivery time.

## Open questions
1. ⏸ What exactly happens on delivery (part of the garment lifecycle questions): is the receiver's name enough, or a signature (`SignatureUrl` exists on the ticket)? Can part of a ticket be delivered?
2. Does a delivered ticket leave this list right away? (We assume yes.)
