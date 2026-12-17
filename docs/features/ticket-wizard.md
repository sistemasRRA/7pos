# Ticket capture wizard

## What it does
At the counter, the cashier creates a ticket for a customer in three steps: **Cliente** (search or register), **Prendas** (each garment and its extras, asked one at a time, the "Starbucks model"), and **Confirmar y cobrar** (an optional advance, [payments](payments.md)). The ticket is stored with **one row per physical garment**, each with its own label code, and every price is frozen at the moment of sale. Printing and photos come in later steps.

## Rules

**Who and for whom** (`TicketService.CreateAsync`)
1. Any **active** branch user can create tickets, **except Marketing**. Unknown users are refused too.
2. The ticket belongs to the **cashier's branch** and to an **active guest**.
3. A ticket needs **at least one garment**.

**Prices** ([pricing](pricing.md), [price lists](price-lists.md))
4. Every price is read again from the **branch's price list at that moment**, never taken from the screen ([ADR 0011](../decisions/0011-only-marketing-controls-catalog-and-prices.md)). The screen only shows a preview.
5. A product without a price in the branch list, or an inactive one, is refused.
6. A modifier the product does not offer (or an inactive one) is refused. The same modifier sent twice is charged once.
7. A percentage extra is a percentage of the **list price**, never of the price with other extras: $100 + Almidón 10% + Express 50% = $160 ([ADR 0012](../decisions/0012-percentage-modifiers-on-list-price.md)). Charges are stored in `Modifier.SortOrder`.
8. Each garment stores its list price (`ListPrice`), its final price (`PriceCharged`) and each extra's charge (`GarmentModifier.ChargeApplied`). Later price changes never change a saved ticket ([data rules](../data-rules.md#3-freeze-prices-at-the-moment-of-sale)).
9. `Subtotal` = sum of the garment prices; `Discounts` = the sum of the promotions the cashier selected and the coupon, evaluated again by the server ([promotions](promotions.md)); there are **no manual discounts** ([ADR 0013](../decisions/0013-no-manual-discounts.md)); `Total = Subtotal − Discounts`; `BalanceDue = Total − advance`.
10. Prices include IVA. The screen breaks the ticket total down, per ticket ([ADR 0010](../decisions/0010-prices-include-iva.md)).

**Numbers**
11. **Folio:** sequential per branch, starting at 1. If two terminals take the same folio at once, the unique index `(branch_id, folio)` refuses one and the service retries with the next number.
12. **Public order number:** 8 random characters without look-alikes (no 0/O, 1/I/L), unique. It is what the customer receives; the folio stays internal.
13. **Garment label** (marcador): `BRANCH-YYYYMMDD-FOLIO-SEQ`, e.g. `DEMO-20261126-000042-03`. The date is the **Mexico City** calendar day, so a ticket at 21:00 is not labeled with the next day.

**Records**
14. The guest's `LastVisitUtc` is set to the ticket time.
15. Each ticket is written to the audit log as `TICKET_CREATED` with ticket ID, folio, total and number of garments.
16. A refused ticket saves nothing.

## Screen
- `/tickets/new`, menu item "Nueva venta" (hidden for Marketing).
- A stepper in the header shows Cliente → Prendas → Cobrar.
- In Prendas the catalog is on the left and the ticket on the right ([design](../design.md#nueva-venta-ticketsnew)). The cashier picks the service line, filters by category chip or searches, and taps a garment card. A side panel opens with its modifier groups in step order (1 Tamaño, 2 Textil…), one chip per option plus "Ninguno", the price breakdown and the quantity ([real catalog](real-catalog.md)). "Agregar al ticket" adds it. "3 × CAMISA, Almidón Medio" becomes 3 garment rows with 3 labels.
- A product sold by the kilo (Lavandería) asks for its **weight** instead of the quantity, and shows the kilos charged ([pricing](pricing.md), rule 8).
- The promised day and time is set by a rule when the ticket is created; the cashier doesn't choose it, and the result screen shows it ([delivery promise](delivery-promise.md)).
- In Cobrar the payment form is on the left and the ticket, read-only, on the right.
- The result screen shows the folio, the public order number, each label code, the payments, the balance due and the change for a cash advance.

## Edge cases
- **A price changes while the cashier is capturing** (a scheduled price starts): the saved ticket uses the price at the moment it is created, and the result screen shows the saved prices.
- **A product or extra is turned off meanwhile:** the ticket is refused with a message and the catalog reloads.
- **Existing branches** got placeholder codes `S001`, `S002`… in the migration. Real codes must be set before labels are printed.
- **Shift:** the ticket belongs to the branch's open shift. Without an open shift it can still be created, but only without an advance ([payments](payments.md)).
- **Several PCs offline** (Phase 2) cannot use "highest folio + 1". Folio generation will need a decision then (roadmap question 7).

## Code
- Rules: [`TicketService`](../../src/SevenPos.Core/Tickets/TicketService.cs), [`BusinessTime`](../../src/SevenPos.Core/Common/BusinessTime.cs)
- Model: [`Ticket`](../../src/SevenPos.Core/Tickets/Ticket.cs), [`Garment`](../../src/SevenPos.Core/Tickets/Garment.cs) (`ListPrice`), [`GarmentModifier`](../../src/SevenPos.Core/Tickets/GarmentModifier.cs), `Branch.Code`
- Tests: [`TicketServiceTests`](../../tests/SevenPos.Core.Tests/TicketServiceTests.cs), [`BusinessTimeTests`](../../tests/SevenPos.Core.Tests/BusinessTimeTests.cs)
- Screen: [`TicketWizard.razor`](../../src/SevenPos.UI/Tickets/TicketWizard.razor), components [`GuestPicker`](../../src/SevenPos.UI/Guests/GuestPicker.razor), [`ProductPicker`](../../src/SevenPos.UI/Tickets/ProductPicker.razor), [`GarmentCapture`](../../src/SevenPos.UI/Tickets/GarmentCapture.razor), [`TicketPanel`](../../src/SevenPos.UI/Tickets/TicketPanel.razor), [`LineList`](../../src/SevenPos.UI/Tickets/LineList.razor), [`Totals`](../../src/SevenPos.UI/Tickets/Totals.razor)

## Not built yet
- Printing the ticket and labels, the photo step (Phase 2).
- Searching and opening existing tickets; cancelling a ticket.
- Editing branch codes.

## Open questions
- IVA breakdown per ticket (current) or per garment? They can differ by cents.
