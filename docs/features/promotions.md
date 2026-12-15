# Promotions and coupons (Promociones and Cupones)

## What it does
Admin and Mercadotecnia set up discounts from the **Comercial** section of the Admin menu. Branch staff never type a discount ([ADR 0013](../decisions/0013-no-manual-discounts.md)); Nueva venta applies the promotions by itself.
- **Promociones** (`/admin/promotions`): cards Total, Vigentes and Usos totales; a table with Nombre, Tipo, Descripción, Vigencia, Días, Sucursal, Usos and Estado; a pop-up to create and edit; Desactivar.
- **Cupones y Códigos** (`/admin/coupons`): cards Total and Activos; a table with Código, Promoción, Caducidad, Usos and Estado; a pop-up to create and edit; Desactivar.
- **Nueva venta**: the ticket on the right shows each discount under Importe, has a **Cupón o código** field, and Cobrar charges the total after discounts. The created ticket, Consulta de tickets and the Corte show the discounts.

Source: the developer's reference screens and notes ([spec](../specs/2026-12-15-promotions-and-coupons.md)); design: [ADR 0019](../decisions/0019-promotions-and-coupons.md).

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
12. When a promotion is **not combinable**, the customer gets the larger of: all the combinable ones together, or the best non-combinable one alone.

**A coupon**
13. **Código:** letters, numbers and hyphens, at most 30. It is stored upper case, and the cashier may type it in any case. It can't repeat another active coupon's code.
14. **Promoción vinculada** must be an active promotion of type Cupón.
15. **Fecha caducidad** is optional (without it, it lasts as long as its promotion). **Usos máximos** 0 means unlimited.
16. **Estado:** *Inactivo* when it or its promotion is off or deactivated, *Vencido* after its date or its promotion's end, *Agotado* with no uses left, otherwise *Activo*. **Usos** counts the tickets created with it.

**In Nueva venta** (`PromotionService`, `TicketService`)
17. While the cashier adds garments or types a coupon, the ticket shows the discounts it would get now. This is a preview.
18. **Crear ticket** recalculates the discounts on the server from the promotions valid at that moment, never from the screen, and saves one discount row per promotion (with its coupon). Total = Importe − discounts; IVA is broken down from that total ([ADR 0010](../decisions/0010-prices-include-iva.md)). The advance can be at most that total.
19. A typed coupon that gives nothing is **refused with its reason**: *No existe*, *Vencido*, *Desactivado*, *Sin usos*, *No válido hoy o en esta sucursal*, or *Un mejor descuento que no se combina*. The ticket is not created until the cashier removes or changes it, so the customer is never charged something different from what was said.
20. Two terminals can't take a coupon's last use: the coupon row is locked while the ticket is created, and the second terminal gets *Sin usos*.

## Edge cases
- A promotion that changes or ends between the preview and **Crear ticket**: the ticket gets what is valid at creation. If the advance is now above the total, the ticket is refused (*El anticipo es mayor que el total*) and the preview refreshes.
- A coupon whose promotion is for another branch or day: *No válido hoy o en esta sucursal*.
- Tickets from before this feature have no discount rows and show Descuentos $0.00.

## Code
- Rules: [`PromotionCalculator`](../../src/SevenPos.Core/Promotions/PromotionCalculator.cs) (pure), [`PromotionService`](../../src/SevenPos.Core/Promotions/PromotionService.cs) (preview, coupon lock), [`PromotionAdminService`](../../src/SevenPos.Core/Promotions/PromotionAdminService.cs) (the screens), [`TicketService.CreateAsync`](../../src/SevenPos.Core/Tickets/TicketService.cs)
- Model: [`Promotion`, `PromotionTarget`](../../src/SevenPos.Core/Promotions/Promotion.cs), [`Coupon`](../../src/SevenPos.Core/Promotions/Coupon.cs), [`TicketDiscount`](../../src/SevenPos.Core/Tickets/TicketDiscount.cs)
- Tests: [`PromotionCalculatorTests`](../../tests/SevenPos.Core.Tests/PromotionCalculatorTests.cs), [`PromotionAdminServiceTests`](../../tests/SevenPos.Core.Tests/PromotionAdminServiceTests.cs), [`TicketPromotionTests`](../../tests/SevenPos.Core.Tests/TicketPromotionTests.cs) (including the last coupon use taken by one of six tickets at once)
- Screens: [`PromotionAdmin.razor`](../../src/SevenPos.UI/Promotions/PromotionAdmin.razor), [`CouponAdmin.razor`](../../src/SevenPos.UI/Promotions/CouponAdmin.razor), [`PromotionText`](../../src/SevenPos.UI/Promotions/PromotionText.cs) (Spanish names and messages); in Nueva venta [`TicketPanel`](../../src/SevenPos.UI/Tickets/TicketPanel.razor) and [`Totals`](../../src/SevenPos.UI/Tickets/Totals.razor)
- Migration: `PromotionsAndCoupons`

## Not built yet
- Several branches per promotion (one or the whole network today), coupons for one customer, a limit per customer.
- Giving a use back when a ticket is cancelled (cancelling is on hold).
- Reactivating a deactivated promotion or coupon, and the **ID** column of the reference.
- Per-garment discounts on the invoice (CFDI); the allocation is computed and can be stored when invoicing needs it.

## Open questions
See the [spec](../specs/2026-12-15-promotions-and-coupons.md#questions-for-the-client-spanish-ready-to-send): which garment is free in 2×1, the discount base with extras, best-for-customer, reusing a coupon, cancelled tickets, several branches.
