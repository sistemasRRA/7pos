# Choosing promotions in Nueva venta, once per customer (2026-12-16)

## Source
The developer, with a screenshot of Nueva venta (Prendas step, empty ticket), after promotions were built to apply by themselves ([previous spec](2026-12-15-promotions-and-coupons.md)):

> also i required to use the promotion here
>
> of crouse if the user use the promotion is not allow to use it again

We explained that promotions already applied by themselves once a garment is in the ticket, and asked whether the ticket should list today's promotions or let the cashier choose, and which promotions are limited to one use per customer. The answer:

> oh i see. but i think it would be better if the user give you the code or we can select the promotion

## Our interpretation
- **Promotions no longer apply by themselves.** In Nueva venta the ticket lists the promotions valid now (dates, days, branch, Activa) with what each would take off these garments. The cashier **selects** the ones the customer asks for, or **types a coupon code**. This is still not a manual discount: only promotions set up by Admin or Mercadotecnia can be chosen, and the amount is computed by the system ([ADR 0013](../decisions/0013-no-manual-discounts.md)).
- **Combining:** several selected promotions add up only if they are all **Combinable**. Selecting a non-combinable one replaces the others; the coupon counts as one more selection.
- **Once per customer:** "the user" is the customer (Invitado). A customer gets **each promotion on one ticket only**, whether it was selected or came from a coupon code. The second time it is shown as already used and can't be chosen. This answers question 4 of the previous spec for every promotion, not only coupons.
- A use counts from the ticket that got it. Whether cancelling a ticket gives it back is still question 5 of the previous spec (cancelling is on hold).
- Superseded from the previous spec: "the POS gives the customer the larger of…" (question 3) no longer happens automatically; the cashier's choice decides, and the screen shows each promotion's amount so the cashier can offer the best one.

## Questions for the client (Spanish, ready to send)

> **Promociones en Nueva venta**
> 1. El cajero **elige** la promoción que pide el cliente (o escribe su código). ¿Está bien, o alguna promoción debe aplicarse sola, sin que el cajero la elija?
> 2. Cada cliente puede usar **cada promoción una sola vez**. ¿Aplica a todas las promociones (también un "10% de invierno"), o solo a cupones y promociones de apertura?
