# Side menu

## What it does
Every screen of a logged-in user has a **top bar** (7Clean logo, the section's name, the user menu with **Cerrar sesión**) and a **side menu** with icons and the sections **Ventas** and **Navegación** ([design](../design.md)). Items without a page yet are hidden until they are built; the plan for them is in the [roadmap](../roadmap.md#menu-sections-2026-12-10).

## Rules
1. **Ventas** (hidden for Mercadotecnia): Nueva venta, Consulta de tickets, **Prendas**, Pagos, Caja (`/cash`, with the Efectivo and Tarjetas tabs). **Prendas** is a group that opens to show Control prendas, Entregas and Inventario prendas, in the order of the garment's life ([developer's decision, 2026-12-11](../specs/2026-12-11-control-prendas.md)).
2. **Navegación:** first a **Dashboard** link (`/dashboard`) for everyone, Mercadotecnia included ([dashboard](dashboard.md)). The **Operaciones** group (Caja / Turnos, Historial de cortes) was removed with its pages ([developer's decision, 2026-12-17](../specs/2026-12-17-promise-laundry-menu.md)). For Admin and Mercadotecnia, an **Admin** group that opens like Prendas, in sections that open and close: **Catálogo** (Servicios, Productos, Modificadores, Precios), **Comercial** (Promociones, Cupones: the two tabs of one page, *Promociones y cupones*) and, for Admin only, **Operación** (Usuarios, Sucursales, Monedas) ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md), [promotions](promotions.md)). Branch staff get a **Catálogo** link instead (`/admin/catalog`, also `/`), read-only.
3. **Pagos** has two tabs: Cobrar (`/pay`) and Por cobrar (`/receivables`). **Inventario prendas** has two: En sucursal (`/inventory`) and Entregadas (`/inventory/delivered`).
4. Mercadotecnia's home (the brand logo) is Productos; everyone else's is Nueva venta.
5. A menu item is highlighted on every page of its section (for example Caja on Efectivo and Tarjetas).
6. The **Prendas** and **Admin** groups open by themselves each time one of their pages is shown, with that page highlighted. A group's button opens or closes it; closed on one of its pages, the group itself is highlighted. Inside **Admin**, opening the group shows only the titles Catálogo, Comercial and Operación; a click on a title shows its pages, **one section open at a time** (developer's decision, 2026-12-17). The section of the current page opens by itself, and is highlighted if it is closed.
7. Below 1024px the side menu is a drawer: the ☰ button in the top bar opens it, and choosing a page closes it.
8. The user menu shows the name and the role in Spanish (Administrador, Cajero…). The brand logo goes to the user's home (rule 4).
9. Hidden until built: Tickets. **Configuración › Config. Caja** is its own heading under Navegación, for the Admin only ([feature doc](config-caja.md)). The reference's **Operación** is the Admin's Operación section ([spec 2026-12-17](../specs/2026-12-17-operations.md)). Removed for now: CRM, Logística, BOH, RRHH, Checador. The Dashboard is back ([spec 2026-12-17](../specs/2026-12-17-dashboard.md)).

## Edge cases
- The Clientes page (`/guests`) still works by address, but it is out of the menu (CRM is removed for now). Nueva venta searches and registers customers.
- The pages still check the role themselves; the menu only hides what a role doesn't use.

## Code
- [`PosLayout.razor`](../../src/SevenPos.UI/Layout/PosLayout.razor) (top bar, menu, drawer), [`MenuItem`](../../src/SevenPos.UI/Layout/MenuItem.cs) (which addresses highlight an item), [`MenuLink`](../../src/SevenPos.UI/Layout/MenuLink.razor), [`MenuGroup`](../../src/SevenPos.UI/Layout/MenuGroup.razor) (the Prendas and Admin groups; `MenuSection` gives a group sections that open and close)
- [`TabBar`](../../src/SevenPos.UI/Shared/TabBar.razor), used by [`CashTabs`](../../src/SevenPos.UI/Cash/CashTabs.razor), [`PaymentTabs`](../../src/SevenPos.UI/Cash/PaymentTabs.razor) and [`InventoryTabs`](../../src/SevenPos.UI/Tickets/InventoryTabs.razor)

## Open questions
- What "Tickets" is (question A in the [roadmap](../roadmap.md#menu-sections-2026-12-10)). Config. Caja was answered by the developer (2026-12-17, [spec](../specs/2026-12-17-config-caja.md)).
