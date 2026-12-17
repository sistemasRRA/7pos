# Consulta de tickets (list and ticket view)

## What it does
The **Consulta de tickets** page searches the branch's tickets and shows four totals at the top: tickets, sales, pending balance and garments. **"Ver"** (or tapping the row) opens the ticket in a dialog with everything about it: the customer, its garments, its totals, every payment with the balance it left, and its invoice request.

Source: the developer's reference screens (2026-12-04; the search box was added the same day).

## Rules

**The list** (`TicketService.ListAsync`)
1. Only the tickets of the **user's branch**, newest first.
2. The search box ("Histórico de la sucursal"); every field is optional:
   - **Folio / Ticket:** the folio (with or without leading zeros) or part of the order number, any case
   - **Cliente:** part of the name (any case) or part of the phone (only digits, spaces or dashes)
   - **Desde / Hasta:** calendar days in Mexico City; "Hasta" includes that whole day
   - **Estatus:** one status, or all
   - **Saldo:** "Con saldo pendiente" or "Liquidados"; both leave out cancelled tickets
   It starts **from the 1st of the month to today**, and **Limpiar** goes back to that. The list changes only on **Buscar** (or Enter).
3. Each row: folio, order number, date, customer, number of garments, total, pending balance and status. Cancelled tickets are listed, with their status.
4. The cards add up **every ticket of the search except cancelled ones**:
   - **Tickets:** how many
   - **Venta total:** the sum of their totals
   - **Saldo pendiente:** what they still owe
   - **Prendas:** how many garments
5. **10 per page** ([paging](../design.md#shared-components)); the cards still count them all. A new search goes back to page 1.
6. Only active branch staff (Cashier, Manager, Admin); Marketing can't.

**The ticket view** (`TicketDialog`)
7. Customer, date and status.
8. Each garment: product, **service line**, **label** (marcador), its extras and its price.
9. Subtotal, each discount (promotion, and its coupon code), total and pending balance.
10. Each payment, oldest first: its naturaleza with a number ("Anticipo 1"), method with card details, **the balance before and after it**, date and amount.
11. **Factura:** the request if there is one. Otherwise, **"Solicitar factura"** when the ticket is paid in full, or a note saying it can be requested once it is ([invoicing](invoicing.md)).
12. **"Cobrar"** when the ticket still owes money: it opens the ticket in Cobrar.

## Edge cases
- **A search with no tickets:** the cards show 0 and the page says there are none.
- **Searching only cancelled tickets:** they are listed, but the cards show 0.
- **Invoice requested from the dialog:** the dialog shows it at once, and the list reloads when the dialog closes.

## Code
- Rules: [`TicketService.ListAsync`](../../src/SevenPos.Core/Tickets/TicketService.cs), `GetAsync` (now with each garment's service line)
- Tests: [`TicketServiceTests`](../../tests/SevenPos.Core.Tests/TicketServiceTests.cs) (section "Tickets list")
- Screens: [`TicketOverview.razor`](../../src/SevenPos.UI/Tickets/TicketOverview.razor) (`/tickets`), [`TicketSearchForm`](../../src/SevenPos.UI/Tickets/TicketSearchForm.razor) (also used by Entregas), [`TicketDialog`](../../src/SevenPos.UI/Tickets/TicketDialog.razor), [`StatusBadge`](../../src/SevenPos.UI/Tickets/StatusBadge.razor)

## Not built yet
- **Entregar ticket:** done in Entregas ([Confirmar entrega](deliveries.md)), not from this dialog.
- **Imprimir ticket** and **Imprimir marcadores** (labels): printing is a feature of its own.

## Open questions
1. ⏸ **Público general:** should a ticket be possible **without registering the customer** (a generic "Público general" guest)? On hold, at the developer's request. Today every ticket needs a registered guest.
