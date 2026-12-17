# Promotions and coupons (Promociones and Cupones)

## What it does
Admin and Mercadotecnia set up discounts from the **Comercial** section of the Admin menu. In Nueva venta the cashier **selects** the promotions the customer asks for, or **types a coupon code**; branch staff never type an amount ([ADR 0013](../decisions/0013-no-manual-discounts.md)). Each customer gets each promotion once.
- **Promociones y cupones**: one page title with two tabs, **Promociones** and **Cupones**, so the two are never mixed up. Each tab has its own address, and its main button sits at the right of the tabs.
- **Promociones** tab (`/admin/promotions`): cards Total, Vigentes and Usos totales; filters **Buscar** (name, or a service or product in the description), **Estado**, **Tipo** and **Sucursal** (Todas, Toda la red or one branch), with "7 de 10"; a table with Nombre, Tipo, Descripción, Vigencia, Días, Sucursal, Usos and Estado; a pop-up to create and edit; Desactivar.
- **Cupones** tab (`/admin/coupons`): cards Total and Activos; filters **Buscar** (part of the code, any case), **Estado** and **Promoción**, with the count; a table with Código, Promoción, Caducidad, Usos and Estado; a pop-up to create and edit; Desactivar.
- **Aplica a** in the promotion pop-up. *Servicios*: chips with **Elegir todos** / **Quitar todos**. *Productos*: narrow by **Servicio** (Tintorería, Lavandería…), then **Grupo** (only the groups of that service), then **Buscar**. Then:
  - **Solo elegidos** shows only the products already chosen. Editing a promotion by product opens with it on.
  - **Elegir los N mostrados** ticks everything the filters show; **Quitar todos** clears the choice.
  - With a service chosen, the chips show only the product name; with all services, "CAMISA · Tintorería".
- **Nueva venta**: the ticket on the right lists **Promociones** (today's, with what each takes off) to select, has a **Cupón o código** field, shows each discount under Importe, and Cobrar charges the total after discounts. The created ticket, Consulta de tickets and the Corte show the discounts.

Source: the developer's reference screens and notes ([spec](../specs/2026-12-15-promotions-and-coupons.md), [choosing and once per customer](../specs/2026-12-16-choosing-promotions.md)); design: [ADR 0019](../decisions/0019-promotions-and-coupons.md).

## Rules

**Who** (`PromotionAdminService`)
1. Only active **Admin** and **Mercadotecnia** users manage promotions and coupons ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)). Every change is audited: `PROMOTION_CREATED`, `PROMOTION_UPDATED`, `PROMOTION_DEACTIVATED`, `COUPON_CREATED`, `COUPON_UPDATED` and `COUPON_DEACTIVATED`.
2. **Desactivar** takes the record out of the list and out of Nueva venta. Old tickets keep their discounts. Nothing is deleted.

**A promotion**
3. **Nombre** is required, at most 100 characters, and can't repeat another active promotion's name (ignoring case).
4. **Tipo** (the screen's names, on the garment's price **with its extras**):
   - **2×1 — Lleva 2 paga 1:** of every two garments it applies to, the cheaper is free (most expensive first, so the 2nd, 4th… are free).
   - **% Descuento general:** a percentage off each garment it applies to.
   - **Volumen → % Descuento:** with at least *Mínimo de prendas* garments it applies to, a percentage off each of them.
   - **Volumen → Precio fijo por prenda:** with at least the minimum, each of those garments costs the fixed price (a cheaper garment doesn't change).
   - **Cupón / Código de redención:** a percentage off, only when the cashier types one of its coupons.
5. Percentages are above 0% and up to 100%; the fixed price is above $0; both take at most 2 decimals. The minimum is 2 garments or more. Values the type doesn't use are not stored.
6. **Aplica a:** **Todo el ticket**, some **Servicios** (Tintorería, Planchado…) or some **Productos** (CAMISA · Tintorería…). Services or products need at least one active choice.
7. It applies between **Fecha inicio** and **Fecha fin** (both included, Mexico City date), on its **Días válidos**, in its **Sucursal** (or **Toda la red**), and only while **Activa**.
8. **Estado:** *Inactiva* when switched off, *Programada* before its start, *Vencida* after its end, otherwise *Vigente*. **Usos** counts the tickets that got it.
9. A promotion with active coupons can't change to another type.

**Combining** (`PromotionCalculator`)
10. Each discount is rounded to the cent per garment and never takes a garment below $0.
11. **Combinable** promotions add up, in this order: products and services, then the whole ticket, then the coupon. Each is computed on what the previous ones left of each garment.
12. A promotion that is **not combinable** goes alone (`PromotionCalculator.CanCombine`: two go together only if both are combinable). In Nueva venta **the last choice wins**, and the coupon counts as a choice:
    - selecting a promotion unselects the ones it doesn't combine with, and removes the coupon if they don't combine: *Se quitó el cupón TEST2: no se combina con meep.*
    - applying a coupon that gives something to these garments unselects the promotions it doesn't combine with: *Se quitó la promoción meep: no se combina con el cupón TEST2.* A coupon that gives nothing removes nothing; it shows its error instead.
    - The server still applies only one non-combinable discount; a selection or coupon it pushes out is refused at **Crear ticket**, never dropped quietly.

**A coupon**
13. **Código:** letters, numbers and hyphens, at most 30. It is stored upper case, and the cashier may type it in any case. It can't repeat another active coupon's code.
14. **Promoción vinculada** must be an active promotion of type Cupón.
15. **Fecha caducidad** is optional (without it, it lasts as long as its promotion). **Usos máximos** 0 means unlimited.
16. **Estado:** *Inactivo* when it or its promotion is off or deactivated, *Vencido* after its date or its promotion's end, *Agotado* with no uses left, otherwise *Activo*. **Usos** counts the tickets created with it.

**In Nueva venta** (`PromotionService`, `TicketService`, [spec 2026-12-16](../specs/2026-12-16-choosing-promotions.md))
17. **Nothing applies by itself.** Once the ticket has garments, **Promociones** lists today's promotions (valid dates, day, branch, Activa; not the Cupón type, which come in through their code) by name, with what each **alone** takes off these garments. The cashier ticks the ones the customer asks for. Without garments the ticket says the promotions appear when garments are added.
18. A promotion **this customer already got** on another ticket shows *Ya la usó este cliente* and can't be ticked. One that gives nothing to these garments shows *No aplica a estas prendas*. **Each customer gets each promotion once**, selected or through any of its coupon codes; a use counts from the ticket that got it.
19. **Crear ticket** evaluates the selection and the coupon again on the server, never from the screen, and saves one discount row per promotion (with its coupon). Total = Importe − discounts; IVA is broken down from that total ([ADR 0010](../decisions/0010-prices-include-iva.md)). The advance can be at most that total.
20. A selected promotion or a coupon that gives nothing is **refused with its reason**: for coupons *No existe*, *Vencido*, *Desactivado*, *Sin usos*, *No válido hoy o en esta sucursal*, *Este cliente ya usó la promoción*, or *No aplica / no se combina*; for promotions *Ya no está vigente*, *Ya la usó este cliente* or *No aplica*. The ticket is not created until the cashier removes it, so the customer is never charged something different from what was said.
21. Two terminals can't take a coupon's last use, nor give the same customer the same promotion twice: the coupon's row and the customer's row are locked while the ticket is created, and the second terminal gets *Sin usos* or *Ya la usó este cliente*.

## Edge cases
- A selected promotion that ends or is switched off between the preview and **Crear ticket**: the ticket is refused (*Ya no está vigente*), the list refreshes and drops it. If a changed amount puts the advance above the total, the ticket is refused (*El anticipo es mayor que el total*).
- **Changing the customer** (Cambiar) refreshes the list: the new customer may already have used some promotions.
- Each promotion's amount in the list is what it takes off **alone**; combined, a later one is computed on what is left, so the ticket's lines can be smaller.
- A coupon whose promotion is for another branch or day: *No válido hoy o en esta sucursal*.
- Coupon first and then a promotion, or the other way round: same result, the last one stays (reported by the developer on 2026-12-17: before this fix, a non-combinable promotion ticked after a non-combinable coupon stayed ticked but gave nothing).
- Tickets from before this feature have no discount rows and show Descuentos $0.00.

## Code
- Rules: [`PromotionCalculator`](../../src/SevenPos.Core/Promotions/PromotionCalculator.cs) (pure), [`PromotionService`](../../src/SevenPos.Core/Promotions/PromotionService.cs) (preview, coupon lock), [`PromotionAdminService`](../../src/SevenPos.Core/Promotions/PromotionAdminService.cs) (the screens), [`TicketService.CreateAsync`](../../src/SevenPos.Core/Tickets/TicketService.cs)
- Model: [`Promotion`, `PromotionTarget`](../../src/SevenPos.Core/Promotions/Promotion.cs), [`Coupon`](../../src/SevenPos.Core/Promotions/Coupon.cs), [`TicketDiscount`](../../src/SevenPos.Core/Tickets/TicketDiscount.cs)
- Tests: [`PromotionCalculatorTests`](../../tests/SevenPos.Core.Tests/PromotionCalculatorTests.cs), [`PromotionAdminServiceTests`](../../tests/SevenPos.Core.Tests/PromotionAdminServiceTests.cs), [`TicketPromotionTests`](../../tests/SevenPos.Core.Tests/TicketPromotionTests.cs) (including a coupon's last use, and one customer at six terminals at once)
- Screens: [`PromotionAdmin.razor`](../../src/SevenPos.UI/Promotions/PromotionAdmin.razor), [`CouponAdmin.razor`](../../src/SevenPos.UI/Promotions/CouponAdmin.razor), [`PromotionText`](../../src/SevenPos.UI/Promotions/PromotionText.cs) (Spanish names and messages); in Nueva venta [`TicketPanel`](../../src/SevenPos.UI/Tickets/TicketPanel.razor) and [`Totals`](../../src/SevenPos.UI/Tickets/Totals.razor)
- Migration: `PromotionsAndCoupons`

## Not built yet
- Several branches per promotion (one or the whole network today), coupons for one customer, promotions that apply by themselves or can be used more than once per customer (questions in the [2026-12-16 spec](../specs/2026-12-16-choosing-promotions.md#questions-for-the-client-spanish-ready-to-send)).
- Giving a use back when a ticket is cancelled (cancelling is on hold).
- Reactivating a deactivated promotion or coupon, and the **ID** column of the reference.
- Per-garment discounts on the invoice (CFDI); the allocation is computed and can be stored when invoicing needs it.

## Open questions
See the [spec](../specs/2026-12-15-promotions-and-coupons.md#questions-for-the-client-spanish-ready-to-send): which garment is free in 2×1, the discount base with extras, reusing a coupon, cancelled tickets, several branches; and in the [2026-12-16 spec](../specs/2026-12-16-choosing-promotions.md#questions-for-the-client-spanish-ready-to-send): the cashier choosing, once per customer for every promotion.
