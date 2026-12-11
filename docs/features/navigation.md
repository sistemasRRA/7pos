# Side menu

## What it does
Every screen of a logged-in user has a **top bar** (7Clean logo, the section's name, the user menu with **Cerrar sesión**) and a **side menu** with icons and the sections **Ventas** and **Navegación** ([design](../design.md)). Items without a page yet are hidden until they are built; the plan for them is in the [roadmap](../roadmap.md#menu-sections-2026-12-10).

## Rules
1. **Ventas** (hidden for Mercadotecnia): Nueva venta, Consulta de tickets, Entregas, Control prendas, Inventario prendas, Pagos, Caja.
2. **Navegación:** Admin, for every role. Admin opens on the first tab the role can see.
3. **Pagos** has two tabs: Cobrar (`/pay`) and Por cobrar (`/receivables`). **Inventario prendas** has two: En sucursal (`/inventory`) and Entregadas (`/inventory/delivered`).
4. **Admin** has one tab per page, by role:
   - everyone: Catálogo (`/admin/catalog`, also `/`)
   - Mercadotecnia: Precios (`/admin/prices`, also `/prices`)
   - Admin: Usuarios (`/admin/users`), Sucursales (`/admin/branches`)
5. A menu item is highlighted on every page of its section (for example Caja on Efectivo, Tarjetas and Cierres de caja).
6. Below 1024px the side menu is a drawer: the ☰ button in the top bar opens it, and choosing a page closes it.
7. The user menu shows the name and the role in Spanish (Administrador, Cajero…). The brand logo goes to Nueva venta (Admin → Catálogo for Mercadotecnia).
8. Hidden until built: Tickets, Operación, Config. Caja. Removed for now: CRM, Logística, BOH, RRHH, Dashboard, Checador.

## Edge cases
- The Clientes page (`/guests`) still works by address, but it is out of the menu (CRM is removed for now). Nueva venta searches and registers customers.
- The pages still check the role themselves; the menu only hides what a role doesn't use.

## Code
- [`PosLayout.razor`](../../src/SevenPos.UI/Layout/PosLayout.razor) (top bar, menu, drawer), [`MenuItem`](../../src/SevenPos.UI/Layout/MenuItem.cs) (which addresses highlight an item), [`MenuLink`](../../src/SevenPos.UI/Layout/MenuLink.razor)
- [`TabBar`](../../src/SevenPos.UI/Shared/TabBar.razor), used by [`CashTabs`](../../src/SevenPos.UI/Cash/CashTabs.razor), [`PaymentTabs`](../../src/SevenPos.UI/Cash/PaymentTabs.razor) and [`AdminTabs`](../../src/SevenPos.UI/Organization/AdminTabs.razor)

## Open questions
- What "Tickets", "Operación" and "Config. Caja" are, (questions A, C and D in the [roadmap](../roadmap.md#menu-sections-2026-12-10)).
