# 0019 · Promotions and coupons

- **Status:** Accepted, amended 2026-12-16 (details to confirm with the client, [questions](../specs/2026-12-15-promotions-and-coupons.md#questions-for-the-client-spanish-ready-to-send), [more](../specs/2026-12-16-choosing-promotions.md#questions-for-the-client-spanish-ready-to-send))
- **Date:** 2026-12-15

## Context
ADR 0013 says a ticket gets a discount only from a promotion or coupon set up by Marketing. The developer shared the reference screens of Promociones and Cupones, with five promotion types, and asked that a promotion apply to the ticket, to services or to products, and that each promotion say whether it combines with others ([spec](../specs/2026-12-15-promotions-and-coupons.md)).

## Decision
- A `Promotion` has a **type** (2×1, % general, Volumen %, Volumen precio fijo, Cupón), a **scope** (ticket, services or products, with `PromotionTarget` rows), its values (percentage, minimum garments, fixed price), dates, valid days, an optional branch, **Enabled** and **Combinable**.
- A `Coupon` is a code linked to a Cupón-type promotion, with an optional expiry date and maximum uses.
- `PromotionCalculator` is a pure function: garments (product, service, price with extras) + the promotions that apply now → the discounts. It allocates each discount to garments, so a combined discount is computed on what is left and never goes below $0.
- When several apply, the customer gets the larger of: all combinable promotions together, or the best non-combinable one alone. Combined ones go in ADR 0013's order: product and service scope, then ticket scope, then the coupon.
- `TicketService` recalculates the discounts when it creates the ticket (never trusting the screen) and stores one `TicketDiscount` row per promotion, with its coupon and amount. `Ticket.Discounts` is their sum.
- Uses are derived from `TicketDiscount` rows (ADR 0007). The typed coupon is locked (`SELECT … FOR UPDATE`) while the ticket is created, so two terminals can't take its last use.

## Amendment (2026-12-16): the cashier chooses, once per customer
The developer asked that the cashier select the promotion or type its code, and that a customer not use a promotion again ([spec](../specs/2026-12-16-choosing-promotions.md)). So:
- Promotions **no longer apply by themselves**. `PromotionService` lists today's promotions with what each takes off; the ticket gets only the selected ones plus the coupon. Still not a manual discount (ADR 0013): the cashier picks among promotions set up by Admin or Mercadotecnia, and the system computes the amount.
- "The larger of all combinable or the best non-combinable" is no longer chosen for the customer. A non-combinable selection goes alone; Nueva venta shows each promotion's amount so the cashier can offer the best.
- **Each customer gets each promotion once**, derived from the `TicketDiscount` rows of the customer's tickets. Creating a ticket with promotions or a coupon locks the customer's row (`FOR UPDATE`), so two terminals can't both give it.

## Alternatives considered
- **Lower each garment's `PriceCharged`:** would mix the discount into the price and lose which promotion gave it. The ticket keeps one row per promotion instead.
- **A uses counter on the coupon:** faster to read, but a second copy of a fact the discount rows already hold.
- **Apply every applicable promotion:** the "Combinable" switch would mean nothing.

## Consequences
- Nueva venta shows the discounts while the cashier builds the ticket; creating the ticket recalculates them.
- A coupon that ran out between the preview and the creation refuses the ticket with a clear message, instead of charging something else.
- Corte de caja already shows Descuentos; it now has amounts.
- Per-garment discounts for an invoice (CFDI) can be derived from the allocation when invoicing is built.
