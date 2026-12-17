# Roadmap

## Phases (from ER revision 2)

| Phase | Scope |
|---|---|
| **1 · Web MVP** | Web app on a central database: catalog and price lists, tickets, payments, shifts, audit, promotions, loyalty |
| 2 · Hybrid and logistics | Windows desktop POS with offline SQLite and sync; CleanCom logistics; back-of-house (damage map, photos, supplies) |
| 3 · Customer experience | Guest portal (PWA), subscriptions, wallet balance, payment links, franchise clearing |
| 4 · IoT | 7Wash machines, kiosks, smart lockers |

## Phase 1, split into deliverable steps

Phase 1 as specified is large for one developer, so it is split:

**1a · Core POS**
1. ✅ Move to PostgreSQL and add the missing foreign keys ([ADR 0005](decisions/0005-postgresql-for-phase-1.md))
   ✅ Organize Core by business area (`Catalog/`, `Tickets/`, `Cash/`, `Guests/`, `Organization/`)
2. ✅ Users and PIN login ([feature doc](features/pin-login.md))
3. ✅ Catalog with price lists per zone ([feature doc](features/price-lists.md))
4. ✅ Guests: search by phone and register ([feature doc](features/guests.md))
5. ✅ Ticket capture wizard, one row per garment ([feature doc](features/ticket-wizard.md))
   ✅ Real catalog: service lines, modifier groups in step order, the 2026 price lists, a list per branch area ([feature doc](features/real-catalog.md)). Sastrería and 7shoes wait for the client (Lavandería: step 28).
6. ✅ Shift open / close (Corte Z), cash withdrawals ([feature doc](features/shifts.md)); the blind count was later replaced (step 16). Built before payments so every payment belongs to a shift. Corte X and the deposit wait for the client.
7. ✅ Payments: advance when the ticket is created and settlement later, by cash, card (type and brand) or link, with the naturaleza chosen by the cashier, on the open shift ([feature doc](features/payments.md)). The advance is only recommended, and nothing is delivered until paid ([answers](specs/2026-11-28-advance-and-receivables.md)).
8. ✅ Garment lifecycle: **Control prendas** moves each garment Recepción → Lavado → Armado, and back one step, with a history row per change; the ticket's status follows its garments ([feature doc](features/garment-control.md), [notes](specs/2026-12-11-control-prendas.md)). **Confirmar entrega** hands over a paid ticket once every garment is Armado ([feature doc](features/deliveries.md)). Who may step back, and what comes after Entregado, are ⏸ open questions.
9. ✅ Users and branches admin, and each terminal chooses its branch ([feature doc](features/user-admin.md)). Built while step 8 waits.
10. ✅ Accounts receivable: Por cobrar page and receivables in the Corte Z ([feature doc](features/receivables.md)). Cancellation with double approval is ⏸ on hold ([answers](specs/2026-11-28-advance-and-receivables.md)).
11. ✅ Invoice requests: a paid ticket has "Solicitar factura" (after the sale, or later in Cobrar); accounting issues the CFDI ([feature doc](features/invoicing.md)). Sending by email comes later.
12. ✅ Consulta de tickets: search the branch's tickets with totals, and a dialog with garments, payments and the factura ([feature doc](features/tickets.md)). Delivery is in Entregas (step 8); printing comes later; "Público general" is ⏸ on hold.
13. ✅ Entregas: the tickets ready to hand over (every garment Armado), with cards and a confirmation dialog ([feature doc](features/deliveries.md)). Confirming came with step 8.
14. ✅ Inventario de prendas: the garments in the branch by stage, by service and product, and by label ([feature doc](features/garment-inventory.md)). Garments move between stages with Control prendas (step 8); delivered garments are in its **Entregadas** tab.
15. ✅ Cierres de caja: the log of closed shifts, with the Corte Z report to view, print or save as a file ([feature doc](features/shift-closures.md)). 
16. ✅ Caja with Efectivo and Tarjetas tabs: count by bill and by card, deposits (cash and card batch), Recibido and change on cash payments, and a close with the cash and card cuadre ([feature doc](features/shifts.md)). The count is no longer blind ([ADR 0015](decisions/0015-caja-shows-expected-amounts.md)).
17. ✅ Price lists follow list A: AA +$10, B −$10, C −$20 for every product; only list A is edited ([ADR 0016](decisions/0016-price-lists-follow-list-a.md), [feature doc](features/price-lists.md)).
18. ✅ Side menu from the reference design: Ventas, Navegación and (step 27) Configuración. Pagos groups Cobrar and Por cobrar; Admin groups Catálogo (Servicios, Productos, Modificadores, Precios), Comercial (Promociones, Cupones) and Operación (Usuarios, Sucursales) (steps 22, 23); Prendas groups Control prendas, Entregas and Inventario prendas (step 8) ([feature doc](features/navigation.md)). The sections still missing are below.
19. ✅ Design, part 1: 7Clean colors and fonts as design tokens, a top bar and an icon side menu following the Vendorin POS kit ([design](design.md)).
20. ✅ Design, part 2: shared component styles (buttons, fields, chips, cards), a side panel, and Nueva venta as a point-of-sale screen: catalog cards with category icons, options in a side panel, the ticket always on the right ([design](design.md#nueva-venta-ticketsnew)).
21. ✅ Design, part 3: Pagos (Cobrar and Por cobrar), with shared tables, badges, tabs, stat cards, ticket details and the payment list ([design](design.md#pagos-pay-receivables)). Next: Consulta de tickets and Entregas, then Caja, Inventario prendas, Login and Admin.
22. ✅ Catalog admin: an **Admin** group in the side menu, **Servicios**, **Productos** (search, filters, a pop-up to create and edit, with the modifiers each product offers) and shared **Modificadores** with the services they apply to, for Admin and Mercadotecnia ([feature doc](features/catalog-admin.md), [ADR 0017](decisions/0017-admin-and-marketing-edit-the-catalog.md), [ADR 0018](decisions/0018-shared-modifiers.md)). Next: **Texturas** ([spec](specs/2026-12-11-catalog-admin.md)).
23. ✅ Promotions and coupons (1b, first part): **Promociones** with five types (2×1, % general, Volumen %, Volumen precio fijo, Cupón) for the whole ticket, some services or some products, with dates, days, branch and a **Combinable** switch; **Cupones y Códigos** with expiry and maximum uses; in Nueva venta the cashier **selects** today's promotions or types a coupon, each customer gets each promotion **once**, and Cobrar charges the total after discounts ([spec 2026-12-16](specs/2026-12-16-choosing-promotions.md)); the Admin group gets the sections Catálogo, Comercial and Operación ([feature doc](features/promotions.md), [ADR 0019](decisions/0019-promotions-and-coupons.md), [spec](specs/2026-12-15-promotions-and-coupons.md)). Six client questions are open. In the same branch as step 22.
   ⏸ **Precios, "personal change":** the developer asked that Precios also mark, with an icon, a list whose price was changed by hand; on hold by the developer's decision (2026-12-15, [spec](specs/2026-12-15-promotions-and-coupons.md)).
24. ✅ Operación (Admin only): **Sucursales** with address, phone, email and the services each one sells, with a **price list per service** (Tintorería → Lista AA, [ADR 0020](decisions/0020-price-list-per-branch-service.md)); **Usuarios** shown by branch, with phone, email and a search by name, phone or email; **Monedas**, one list of currencies with manual exchange rates, and Cobrar shows the amount converted ([user admin](features/user-admin.md), [currencies](features/currencies.md), [spec](specs/2026-12-17-operations.md)).
   ⏸ **Paying in another currency:** the payment is still recorded in pesos; six client questions are open (change, drawer and Corte, cards, the rate, rounding, invoices).
25. ✅ Operaciones (same branch as step 24): an **Operaciones** group under Navegación with **Caja / Turnos** (cards Tickets, Venta, Cobrado, Efectivo; the open shift with its breakdown; **Corte X**, a printable partial summary that leaves the shift open; **Corte Z — Cerrar turno**) and **Historial de cortes** (20 per page with page numbers); an Admin chooses the branch on both pages. Ventas › Caja stays as it was (Efectivo and Tarjetas) ([shift closures](features/shift-closures.md), [shifts](features/shifts.md)). **Removed on 2026-12-17:** the group and both pages, Corte X included; the rules stay in Core ([spec](specs/2026-12-17-promise-laundry-menu.md)).
26. ✅ Dashboard: **Navegación › Dashboard** (`/dashboard`) for every role: historical net sales and garments, average ticket, recurrence, the 48-hour promise, garments to deliver and late, receivables, **Hoy**, **Indicadores comerciales**, sales for the last 14 days, payment methods, top services, ticket statuses and the latest tickets. Admin and Mercadotecnia choose the branch ([feature doc](features/dashboard.md), [spec](specs/2026-12-17-dashboard.md)).
   ⏸ Seven client questions: the 48-hour promise and late garments (a promised date per ticket?), Penetración / 10,000, Ticket por cliente, new and recurring customers, and who sees it.
27. ✅ Config. Caja, part 1 (Configuración Ticket): a **Configuración** heading under Navegación, Admin only, with **Config. Caja** (`/settings/cash-register`): per branch, the ticket's logo, Datos del negocio (name, RFC, footer, and the branch's address and phone), the printers' profiles and names, **contracts** with the services they print for (a service in at most one contract per branch), the switch **Imprimir marcadores por prenda**, and a live preview ([feature doc](features/config-caja.md), [spec](specs/2026-12-17-config-caja.md)). Next: part 2, **printing** with QZ Tray; part 3, **Notificaciones Caja**.
   ⏸ Five client questions: name and RFC per branch, contracts per branch, markers per conjunto, the printer models, and whether managers change anything.
28. ✅ Delivery promise and Lavandería by the kilo (branch `fix/styles`): each ticket is promised for a day and time (24 h urgent, 48 to 72 h standard, 20 days for 7PLUS; the maximum per service in Servicios) ([feature doc](features/delivery-promise.md)), and Lavandería costs $69 per kilo, minimum 6, rounding up ([pricing](features/pricing.md)).
   ⏸ Five client questions: Sundays, mixed tickets, urgent 7PLUS, the limit for the notice and the labels ([spec](specs/2026-12-17-promise-laundry-menu.md)). Next: the notice, the delivery times and the daily production list ([spec](specs/2026-12-17-delivery-promise.md)).

## Menu sections (2026-12-10)

The reference menu is the plan for what is left of Phase 1. One row per item; an item without a page stays **hidden** until it is built. Each row is finished as its own step, in this order, once its questions are answered.

| Menu item | State | What is missing |
|---|---|---|
| Nueva venta | ✅ Built (steps 5, 23) | Printing the ticket |
| Tickets | ❓ Not built | What it shows, next to Consulta de tickets (question A) |
| Consulta de tickets | ✅ Built (step 12) | Printing the ticket; "Público general" ⏸ |
| Entregas | ✅ Built (steps 13, 8) | Signature, delivery receipt; the delivery summary's data beyond Inventario › Entregadas ([notes](specs/2026-12-11-control-prendas.md), question 9) |
| Control prendas | ✅ Built (step 8) | Who may step back ⏸, when a garment enters ⏸ ([questions](specs/2026-12-11-control-prendas.md)) |
| Inventario prendas | ✅ Built (steps 14, 8) | Generar reporte, branch selector |
| Pagos | ✅ Built (steps 7, 10) | Payment links; cancellation with double approval ⏸ |
| Caja | ✅ Built (steps 6, 15, 16, 25) | The deposit formula, Generar último archivo |
| Admin | ✅ Built (steps 3, 9, 17, 22, 23, 24) | Texturas (next branch); creating price lists; Precios "personal change" ⏸ |
| Operación | ✅ Built in the Admin group (step 24) | Recording payments in another currency ⏸ |
| Dashboard | ✅ Built (step 26) | Penetración / 10,000 ([questions](specs/2026-12-17-dashboard.md)) |
| Config. Caja | ✅ Part 1 built (step 27) | Printing (QZ Tray); Notificaciones Caja ([spec](specs/2026-12-17-config-caja.md)) |

Suggested order: **Tickets** as its answer arrives. While they wait, finish the "What is missing" of the built sections.

**Removed for now** (developer's decision, 2026-12-10): **CRM, Logística, BOH, RRHH and Checador** are not in the menu (the Dashboard came back on 2026-12-17, step 26) and not planned for Phase 1. Logística and BOH were already Phase 2. The Clientes page (`/guests`) still works, but it is out of the menu; customers are searched and registered in Nueva venta.

Questions for the menu (Spanish, ready to send):

> A. En el menú aparecen "Tickets" y "Consulta de tickets". ¿Qué muestra "Tickets"? ¿Son los tickets del día o del turno, una lista de trabajo para el cajero, u otra cosa?
> B. "Control prendas": ¿aquí se cambian los estatus de cada prenda (lavado, planchado, ensamblado…)? ¿Quién lo usa: la sucursal, la planta o los dos?
> ~~C. "Operación": ¿qué pantallas o reportes incluye?~~ Answered by the developer (2026-12-17): Sucursales, Usuarios and Monedas.
> ~~D. "Config. Caja": ¿qué se configura?~~ Answered by the developer with reference screens (2026-12-17, [spec](specs/2026-12-17-config-caja.md)).

**1b · Promotions and coupons:** ✅ rule-based promotions, coupons and ticket discounts (step 23). Still to come: campaigns, several branches per promotion, coupons for one customer, depending on the client's answers.

**1c · Smart Loyalty:** points ledger, earn and redeem rules, WhatsApp OTP.

Done so far: solution structure, entities, pricing calculator with tests, demo catalog page, generated database diagram, documentation.

## Known issues
None open.

## Client questions

Answers received are recorded in [specs](specs/README.md) with the client's original text.

### Answered (2026-11-26) → [answers](specs/2026-11-26-client-answers.md)
- **Taxes:** prices already include 16% IVA; the system only breaks it down ([ADR 0010](decisions/0010-prices-include-iva.md)).
- **Missing price:** a product whose service the branch doesn't offer, or without a price in that service's list in the branch, is not sold. Only Marketing creates items and sets prices ([ADR 0011](decisions/0011-only-marketing-controls-catalog-and-prices.md)).
- **Cash withdrawals:** shown in the shift close, which states how much cash to deposit the next day.
- **Garment status history:** records ticket, guest and garment label per change. Detailed explanation pending.

### Answered (2026-11-26, second round) → [answers](specs/2026-11-26-modifiers-discounts-price-lists.md)
- **Modifier order:** percentages apply to the list price, never compound: $100 + 10% + 50% = $160 ([ADR 0012](decisions/0012-percentage-modifiers-on-list-price.md)).
- **Manual discounts:** not allowed; discounts come only from promotions ([ADR 0013](decisions/0013-no-manual-discounts.md)).
- **Price lists:** Marketing's 2026 lists A, AA, B and C, with extras in groups. New follow-ups are in the answers file.

### Answered (2026-11-26, third round) → [answers](specs/2026-11-26-modifier-groups-and-full-list-a.md)
- **Modifier groups:** shared by every service (ADR 0018), asked in step order (1–8), at most one option per group, only the groups assigned to each product.

### Answered (2026-11-28) → [answers](specs/2026-11-28-advance-and-receivables.md)
- **Advance:** recommended, not required; no minimum.
- **Delivery:** nothing is handed over until the ticket is fully paid.
- **Accounts receivable:** tracked in a report and in the Corte Z (this shift and the branch's historical total). A ticket stays receivable until it is cancelled.
- **Cancellation:** a new Administración role approves cancellations that Operaciones or a facilitador request. ⏸ On hold, with follow-up questions in the answers file.

### Answered (2026-12-10) → [rule](specs/2026-12-10-price-list-rule.md)
- **Price lists:** AA, B and C are list A +$10, −$10 and −$20, for every product, with no exceptions ([ADR 0016](decisions/0016-price-lists-follow-list-a.md)).

### Still open
On hold, needed for the **real catalog** (details in the [third round](specs/2026-11-26-modifier-groups-and-full-list-a.md#questions-found-in-the-full-list-on-hold)):
1. **Catalog details:** which groups each product gets, the $0 "Política de calidad" and 7shoes items, "Dificultad jr 205%", the duplicated SUDADERA, which branches use which list.

Not blocking, but needed before going live:
2. *(Answered: no manual discounts, see above.)*
3. **IVA details:** confirm `IVA = Total − round(Total / 1.16, 2)`, per ticket; any 8% border-zone branch. *(CFDI: customers do ask for invoices; the request is built, see [invoicing](features/invoicing.md).)*

Blocking the **shift close** and **garment lifecycle**:
4. **Deposit formula:** cash collected − withdrawals? Does the opening float stay in the drawer? (Deposits are recorded as typed meanwhile.)
5. **Withdrawal fields:** reason, who authorizes, signature or receipt?
6. **Status history details:** who / when / from → to, location, per garment or per ticket, when to notify the customer.

Not blocking yet:
7. **Several PCs per branch:** affects folio generation, especially offline in Phase 2.
8. **Automatic logout** after how many idle minutes? Manager unlock? PIN length? (see [PIN login](features/pin-login.md))
9. **Blind count:** may the cashier see the expected amounts while counting? ([ADR 0015](decisions/0015-caja-shows-expected-amounts.md))
10. **ID types:** ER rev. 2 mixes integer and UUID keys; we use UUIDs everywhere. Acceptable?
11. **Offline points and wallet (Phase 2):** can points be spent offline? How do we prevent double spending?
12. **Hash chain scope** for the audit log and ledger: per branch, per guest, or global?
13. **Phase 1 scope:** is splitting it into 1a / 1b / 1c acceptable?
14. **Price list rule:** any list A price of $20 or less? Do fixed-amount extras change per list? ([questions](specs/2026-12-10-price-list-rule.md))
15. **Promotions and coupons:** which garment is free in 2×1, discounts with or without extras, best-for-customer when one doesn't combine, reusing a coupon, a cancelled ticket's coupon use, several branches per promotion ([questions](specs/2026-12-15-promotions-and-coupons.md#questions-for-the-client-spanish-ready-to-send)); the cashier choosing promotions and once per customer for every promotion ([questions](specs/2026-12-16-choosing-promotions.md#questions-for-the-client-spanish-ready-to-send)).
