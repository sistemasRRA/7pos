# Side menu

## What it does
Every screen of a logged-in user has a **side menu** like the reference design: a blue column with the sections **Ventas** and **Navegación**, the user's name and **Salir**. Items without a page yet are hidden until they are built; the plan for them is in the [roadmap](../roadmap.md#menu-sections-2026-12-10).

## Rules
1. **Ventas** (hidden for Mercadotecnia): Nueva venta, Consulta de tickets, Entregas, Inventario prendas, Pagos, Caja.
2. **Navegación:** Admin, for every role. Admin opens on the first tab the role can see.
3. **Pagos** has two tabs: Cobrar (`/pay`) and Por cobrar (`/receivables`).
4. **Admin** has one tab per page, by role:
   - everyone: Catálogo (`/admin/catalog`, also `/`)
   - Mercadotecnia: Precios (`/admin/prices`, also `/prices`)
   - Admin: Usuarios (`/admin/users`), Sucursales (`/admin/branches`)
5. A menu item is highlighted on every page of its section (for example Caja on Efectivo, Tarjetas and Cierres de caja).
6. On a narrow screen the menu becomes a bar on top.
7. Hidden until built: Tickets, Control prendas, Operación, Config. Caja. Removed for now: CRM, Logística, BOH, RRHH, Dashboard, Checador.

## Edge cases
- The Clientes page (`/guests`) still works by address, but it is out of the menu (CRM is removed for now). Nueva venta searches and registers customers.
- The pages still check the role themselves; the menu only hides what a role doesn't use.

## Code
- [`PosLayout.razor`](../../src/SevenPos.UI/Layout/PosLayout.razor) (the menu and which item is active)
- [`TabBar`](../../src/SevenPos.UI/Shared/TabBar.razor), used by [`CashTabs`](../../src/SevenPos.UI/Cash/CashTabs.razor), [`PaymentTabs`](../../src/SevenPos.UI/Cash/PaymentTabs.razor) and [`AdminTabs`](../../src/SevenPos.UI/Organization/AdminTabs.razor)

## Open questions
- What "Tickets", "Operación" and "Config. Caja" are, and who uses "Control prendas" (questions A–D in the [roadmap](../roadmap.md#menu-sections-2026-12-10)).
