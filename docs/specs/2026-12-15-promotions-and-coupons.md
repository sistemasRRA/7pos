# Promociones and Cupones, and the Admin sections (2026-12-15)

## Source
The developer, with reference screens of the Admin section:
- **Side menu:** Admin opens into sections. **Catálogo:** Servicios, Productos, Modificadores, Texturas, Listas de Precios. **Comercial:** Promociones, Cupones.
- **Promociones:** cards Total (2), Vigentes (0), Usos totales (0); a table ID, Nombre, Tipo, Descripción, Vigencia, Días, Sucursal, Usos, Estado, Acciones (edit, delete); "Nueva Promoción". Rows: "01 · APERTURASATELITE · Cupón / Código · 10% desc. con código · 2026-07-09 → 2026-08-15 · Todos · Toda la red · 0 · Inactiva" and "VPF-001 · Promo Invernal · Volumen → Precio fijo · A partir de 6 prendas → $200.00 c/u · 2026-12-02 → 2027-01-02 · Todos · Santa Fe · 0 · Inactiva".
- **Nueva Promoción pop-up:** Nombre *, Tipo de Promoción * (2×1 — Lleva 2 paga 1; % Descuento general; Volumen → % Descuento; Volumen → Precio fijo por prenda; Cupón / Código de redención), Fecha Inicio, Fecha Fin, Días Válidos (Dom … Sáb, Todos los días), Sucursal (Toda la red), Activa.
- **Cupones y Códigos:** cards Total (2), Activos (2); a table Código, Promoción, Caducidad, Usos ("0 / 999999999", "0 / ∞"), Estado (Vencido, Activo), Acciones; "Nuevo Cupón".
- **Nuevo Cupón pop-up:** Código * (EJ: VERANO2026), Promoción Vinculada *, Fecha Caducidad, Usos Máximos (0 = ilimitado), Activo.

> for the precios i required that they can create or modify the preces of the item and also if they create a personal change of the price show a icon that show that the list was change

> also in the admin i required a new tap
>
> for example when i click admin it display  2 opcion the catalogo and comercial as show in the picture
>
> i required to create the modulke of promociones and cupones, i send you how the page look like of both and then pop of create and edit

Answers to our follow-up questions (1: what a "personal change" of a price is; 2: the promotion types; 3: what a promotion applies to; 4: combining promotions), and to whether this goes in its own branch:

> we are going to do it in the same branch
>
> 1 we are going to hold that feature so we are going to skip it
>
> 2 i just add the ss
>
> 3 i required that be dynamic, by producto, by ticket, services.
>
> 4 unable and enable if the user allow convine or use many promotion/discound

## Our interpretation
- **Precios ("personal change" of a price):** on hold ⏸ by the developer. Today Precios already creates and changes prices, in Lista A; AA, B and C follow it ([ADR 0016](../decisions/0016-price-lists-follow-list-a.md)).
- **Same branch:** the Admin sections, Promociones, Cupones and applying them in Nueva venta go in `feature/catalog-admin`.
- **Admin sections:** the Admin group shows **Catálogo** (Servicios, Productos, Modificadores, Precios), **Comercial** (Promociones, Cupones) and, for Admin, **Operación** (Usuarios, Sucursales), as in the reference of 2026-12-11. Texturas appear when they are built.
- **What a promotion applies to** ("dynamic"): the whole **ticket**, some **services** (Tintorería, Planchado…) or some **products** (CAMISA de Tintorería…).
- **The five types**, on the garment's price with its extras (list price + modificadores):
  - **2×1 — Lleva 2 paga 1:** of every two garments it applies to, the cheaper one is free.
  - **% Descuento general:** a percentage off what it applies to.
  - **Volumen → % Descuento:** from a minimum number of garments it applies to, a percentage off them.
  - **Volumen → Precio fijo por prenda:** from a minimum number of garments, each costs a fixed price (if it costs more).
  - **Cupón / Código de redención:** a percentage off, only when the cashier types one of its coupon codes.
- **Combinar** is a switch on each promotion. When several apply, the POS gives the customer the **larger** of: all the combinable ones together, or the best non-combinable one alone. Combined discounts follow ADR 0013's order (products and services, then the ticket, then the coupon), each on what is left of each garment's price.
- **When it applies:** between Fecha inicio and Fecha fin, on its Días válidos, in its Sucursal (or the whole network), and only while **Activa**. Mexico City time.
- **Cupones:** a code (letters and numbers, unique, upper or lower case is the same) linked to a Cupón-type promotion, with an optional expiry date and maximum uses (0 = unlimited). A use is a ticket created with it. Two terminals can't use the last use at once.
- **Usos** counts the tickets that got the promotion or used the coupon.
- **"Eliminar"** deactivates: old tickets keep their discounts.
- **Who:** Admin and Mercadotecnia ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)). Branch staff never type a discount ([ADR 0013](../decisions/0013-no-manual-discounts.md)).
- The prices include IVA: the discount lowers the total, and IVA is broken down from the new total ([ADR 0010](../decisions/0010-prices-include-iva.md)).
- The **ID** column of the reference (01, VPF-001) is not built, like the catalog's (question 3 of the [catalog admin spec](2026-12-11-catalog-admin.md)).

## Questions for the client (Spanish, ready to send)

> **Promociones y cupones**
> 1. **2×1:** de cada dos prendas, ¿la gratis es la más barata? ¿El precio incluye los extras (almidón, urgente…)?
> 2. ¿Los descuentos se calculan sobre el precio de la prenda **con extras** o solo sobre el precio de lista?
> 3. Si en un ticket aplican varias promociones y alguna **no se combina**, el sistema da al cliente la opción de **mayor descuento**. ¿Están de acuerdo?
> 4. **Cupones:** ¿un mismo cliente puede usar el mismo código varias veces? ¿Hay cupones para un solo cliente?
> 5. Si se **cancela** un ticket que usó un cupón, ¿se devuelve el uso?
> 6. Una promoción, ¿aplica a una sola sucursal o a toda la red, o puede ser a **varias sucursales**?
