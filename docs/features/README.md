# Features

One file per business area, written **when the feature is built** (not before). Each file explains the business rules in plain language, links to the code and tests, and lists the edge cases.

| Feature | Status |
|---|---|
| [Pricing](pricing.md) | Built (base price + modifiers) |
| [PIN login](pin-login.md) | Built |
| [Guests](guests.md) (search and register) | Built |
| [Price lists](price-lists.md) (per zone, IVA breakdown) | Built |
| [Ticket capture wizard](ticket-wizard.md) | Built (no discounts yet) |
| [Delivery promise](delivery-promise.md) (24 h urgent, 48 to 72 h, 7PLUS 20 days; set by the system) | Built (the notice and the production list not yet) |
| [Real catalog](real-catalog.md) (service lines, groups in step order, 2026 lists, branch areas) | Built for Tintorería, Planchado, 7PLUS, and Lavandería by the kilo |
| [Shifts / Caja](shifts.md) (Efectivo and Tarjetas tabs, counts, deposits, withdrawals, Corte Z) | Built (the deposit formula waits for the client) |
| [Payments](payments.md) (advance, settlement, Cobrar page) | Built for cash and card |
| [Users and branches admin](user-admin.md) (users by branch with search, branches with a price list per service) | Built |
| [Currencies](currencies.md) (Monedas: exchange rates, the total converted in Cobrar) | Built (recording foreign payments ⏸) |
| [Accounts receivable](receivables.md) (Por cobrar, receivables in the Corte Z) | Built (cancellation with double approval on hold) |
| [Consulta de tickets](tickets.md) (search with totals, ticket view) | Built (printing not yet; delivery is in Entregas) |
| [Control prendas](garment-control.md) (each garment Recepción → Lavado → Armado, with history) | Built (ticket status from garments ⏸) |
| [Inventario de prendas](garment-inventory.md) (garments in the branch by stage, service and label) | Built (report file and branch selector not yet) |
| [Corte Z report](shift-closures.md) (shown and printed at the close) | Built (Historial de cortes and Corte X: screens removed, rules kept) |
| [Entregas](deliveries.md) (tickets to hand over, confirmation dialog) | Built, with Confirmar entrega |
| [Invoice requests](invoicing.md) (factura at the end of the ticket, or later) | Built: records the request; accounting issues the CFDI |
| [Catalog admin](catalog-admin.md) (Servicios, Productos and Modificadores, for Admin and Mercadotecnia) | Built (Texturas next) |
| [Promotions and coupons](promotions.md) (Promociones, Cupones, discounts in Nueva venta) | Built (client questions open) |
| [Dashboard](dashboard.md) (a branch's figures from day 1, today, four charts, the latest tickets) | Built (client questions open) |
| [Config. Caja](config-caja.md) (per branch: logo, business details, printers, contracts per service, markers, with a ticket preview) | Part 1 built (printing and email notifications next) |
| [Side menu](navigation.md) (top bar, icon menu, drawer on small screens; Dashboard link; Prendas and Admin groups; Configuración for the Admin) | Built (Tickets not yet) |
| Garment lifecycle | On hold: waiting for the client ([questions](../specs/2026-11-27-garment-lifecycle-questions.md)) |

Use this outline for new feature docs:

```markdown
# Feature name
## What it does        (2–3 sentences, business language)
## Rules               (numbered; each one should have a test)
## Edge cases          (what happens when…)
## Code                (links to services, pages, tests)
## Open questions
```
