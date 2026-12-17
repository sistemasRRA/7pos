# Design audit (2026-12-17)

A review of every page of 7Pos, to plan the rest of the redesign. The developer's answers are in [spec 2026-12-17](specs/2026-12-17-design-audit.md): **touch first** (counters have a touchscreen or tablet), **Cerrar caja stays** in Ventas › Caja, and **the order below stands**. It is a **to-do list for the developer to choose from**: nothing here has been changed yet. Each fix becomes its own branch from `dev`, as in [design.md](design.md).

## How it was done
- **Pages:** all 24 pages, as the Admin, on a copy of the local database (21 tickets, 137 products).
- **Screenshots:** desktop (1440px) and phone (390px), full height, taken with [`tools/ui-screenshots.ps1`](../tools/ui-screenshots.ps1). Run it again to see the current state.
- **Checklist:**
  - Is the main action obvious?
  - Is the page consistent with the redesigned screens (Nueva venta, Pagos, Dashboard)?
  - Does color carry meaning?
  - Does the page work on a phone or tablet?
  - Does it still work with a real amount of data?
- **Not reviewed:** the login screen, the dialogs (Nueva venta steps 2–3, Cobrar, Corte Z, the Admin pop-ups) and the printed tickets. They need clicks to open and come next.

**Priority:**
- **P1:** it confuses or slows down the cashier every day, or it breaks on some screens.
- **P2:** inconsistent or heavy, but it works.
- **P3:** polish.

## What already works well
Keep these and copy them:
- **The redesigned screens:** Nueva venta, Pagos (Cobrar, Por cobrar), Servicios, Promociones, Usuarios, Caja / Turnos and the Dashboard. They share:
  - the side menu;
  - the stat cards;
  - the tables with uppercase headers;
  - the status badges;
  - a blue primary button at the top right.
- **Clear help text** where it matters, for example "Escribe el celular completo, sus últimos 4 dígitos o parte del nombre…" and "Ninguna prenda se entrega hasta que el ticket esté pagado por completo."
- **The search-first pages** (Nueva venta, Cobrar): one field, one button and Enter. They are the fastest pages in the app.

## Cross-cutting issues (fix once, every page improves)

| # | Issue | Where | Priority |
|---|---|---|---|
| C1 | **Two button styles live side by side.** The old green buttons ("Realizar depósito", "Cerrar caja") and the old blue ones are local styles with raw colors, next to the new `primary`/`secondary` in components.css. 36 component styles still use raw hex colors instead of the tokens. | Caja, Precios, Clientes, factura, PIN pad, Entregas, Control prendas, Inventario | P1 |
| C2 | **Lists with no paging.** Productos (137 rows, 9,000px tall) and Precios (137 rows) load everything at once, and Consulta de tickets will grow every day. The `Paginator` component exists but only Historial de cortes uses it. | Productos, Precios, Consulta de tickets, Control prendas, Inventario | P1 |
| C3 | **Wide tables break on phones.** The pages themselves are 449px (Catálogo) and 642px (Precios) wide on a 390px screen, so the whole page scrolls sideways. In other tables the last columns are cut off (Consulta de tickets, Caja). | Precios, Catálogo, Consulta de tickets, Caja, Control prendas | P1 |
| C4 | **Search forms are too big.** Consulta de tickets, Entregas and Inventario use a two-column form with 4–6 large fields plus Limpiar/Buscar, which takes half the screen before any result. The redesigned pages (Promociones, Usuarios) use **one row**: search, selects, count. | Consulta de tickets, Entregas, Inventario | P2 |
| C5 | **The same page header everywhere.** Some pages have an icon and the main button in the title row (Servicios, Usuarios, Promociones); others have neither (Consulta, Entregas, Caja, Precios). The rule: icon + title on the left, the one main action on the right. | Most older pages | P2 |
| C6 | **Color without meaning.** Every total in a column is green (Consulta de tickets, Caja, Tarjetas), and stat card values get random colors ("Sucursal Demo" in blue, "Admin" in green). Green should mean "good/collected" and red "owed/missing"; everything else should stay in the text color. | Consulta de tickets, Caja, stat cards | P2 |
| C7 | **A disabled button looks like a grey button.** "Limpiar" and "Limpiar filtros" show as solid grey when there is nothing to clear, so they look broken. Use the `secondary` (white) style, which looks fine disabled too. | Consulta de tickets, Entregas, Inventario | P2 |
| C8 | **Empty states are a line of text.** "No hay tickets listos para entregar…" sits under the form with nothing else. A small card with an icon, the message and the next step reads better and looks intentional. | Entregas, Depósitos, Retiros, Clientes | P3 |
| C9 | **Dates are shown as mm/dd/yyyy** in the date fields (Consulta, Entregas, Inventario). The browser formats these fields in its own language, so they will look right on a browser set to Spanish (México). Check on the branches' computers; if they show English, set the language in the browser, not in code. | Date filters | P3 (check) |
| C10 | **Loading is the word "Cargando…".** Grey placeholder blocks the size of the content keep the page from jumping when the data arrives. | Every page with data | P3 |
| C11 | **Touch first.** Counters have a touchscreen or tablet (developer's answer). Everything to tap must be at least 44px tall and 8px apart, and nothing may depend on hover. Today the icon buttons in tables (about 40px) and the menu items are close to that; the chips and small links are under it. | Every page | P1 |

## Page by page

### Ventas
- **Nueva venta:** P3. Fine. The step 1 card is narrow on a wide screen; it could show the **last customers served today** under the search, so a returning customer is one click away.
- **Consulta de tickets:**
  - P1: no paging (C2), and the table is cut off on phones (C3).
  - P2: the search form takes half the screen (C4); every Total is green (C6).
  - P2: a solid blue **Ver** button on every row makes 19 equal buttons compete with each other. Make the whole row clickable, or use a light (secondary) button.
- **Control prendas:**
  - P2: the Acciones column mixes a status label ("Lista para entregar") with buttons. The status belongs in the Estatus column; Acciones should hold only buttons, always in the same place.
  - P2: the two actions (green arrow forward, blue undo) look like two different kinds of thing. Use one button style, with an icon and a short label ("Avanzar", "Regresar") or a tooltip.
  - P3: the marker code (S001-20261210-000012-01) is long and in bold mono. The meaningful part is the end (ticket and garment), so show the full code smaller and highlight the end.
- **Entregas:**
  - P1: the page's job is to find the ticket the customer came to pick up, but it starts with a 4-field form (C4). Use one search field, as in Cobrar.
  - P3: the empty state (C8).
- **Inventario prendas:**
  - P2: the filters form (C4); the grey "Limpiar filtros" (C7).
  - P2: in "Resumen por servicio y prenda" the numbers don't sit under their headers (left-aligned headers over right-aligned numbers).
- **Pagos (Cobrar, Por cobrar):** already redesigned. P3: the empty space beside the search on Cobrar could show today's tickets that still owe money.
- **Caja (Efectivo, Tarjetas):** the busiest older page.
  - P1: **"Diferencia −$1,647.17" and "Faltante" show in red before anything is counted.** It reads like money is missing. Show "—" until there is a saved count.
  - P1: the old green buttons (C1), and the page has three main actions (Realizar depósito, Cerrar caja, Guardar conteo). **Cerrar caja stays** (developer's answer): only one of them should look primary.
  - P2: "Fondo inicial" appears twice (in "Caja abierta" and in the cards). Sucursal, Abrió and Inicio de turno are facts, not figures: show them as one line, as Caja / Turnos does.
  - P2: the page is very long (about 2,100px). The order should follow the task: count → difference → save; the movement lists (pagos, depósitos, retiros) can go below or fold away.

### Navegación
- **Dashboard:** new. See the improvements suggested after the PR (actions first, clickable items, comparisons, a period selector).
- **Caja / Turnos, Historial de cortes:** redesigned. Nothing major.

### Admin
- **Servicios, Promociones y cupones, Usuarios, Sucursales, Monedas:** redesigned.
  - P3: on Usuarios, "Nuevo PIN" is the only action written as text among icon buttons. Make it an icon with a label, like the rest.
- **Productos:** P1, no paging (C2): 137 rows on one page. Otherwise it is good (search, filters, chips).
- **Modificadores:** fine.
- **Precios:** the oldest page in the app.
  - P1: no paging (C2), and it overflows on phones (C3).
  - P2: no header or icon (C5), and the old blue button style (C1).
  - P2: the table uses only about 60% of the width, and the Categoría text wraps onto two lines.
  - P2: no search, unlike Productos.
  - P2: the "Sucursales" section is lost at the very bottom, after 137 rows.
- **Catálogo** (branch staff): P1, the chips row overflows on phones (C3). On a computer it is clear and fast.
- **Clientes** (`/guests`, not in the menu): P3, the old style, and the top bar shows no section name. It only matters if CRM comes back.

### Data, not design
The demo data has a service named **"meep"** and a product **"pantalon de mujer"** in lowercase, among products written in capitals. Clean it before showing the app to the client, so it doesn't look like a design problem.

## Suggested order
Progress: step 1 ✅ (`feature/design-shared`).

Each step is one branch from `dev`, done when it is merged ([CLAUDE.md](../CLAUDE.md)).

1. ✅ **`feature/design-shared`:** C11 (touch sizes), C1 (one button style; tokens instead of raw colors), C5 (one page header), C7 (Limpiar as secondary), C4 (a one-row filter bar as a shared component), and the Paginator ready to drop in. Every older page gets better without being redesigned yet.
   Done: `PageHeader` on every page; `FilterBar` on Productos, Promociones, Cupones and Usuarios; the old local buttons and messages removed (one look everywhere; "Realizar depósito" is now secondary, so Caja has one main button at the top); everything to tap is 44px, the Paginator included. Left for the screen branches: the raw colors in the older pages' layout styles, and the three big search forms (Consulta, Entregas, Inventario), which become a `FilterBar` in their own branch.
2. **`feature/design-caja`:** Caja Efectivo and Tarjetas. It is the busiest older page, and the red "Diferencia" before counting is the most confusing thing in the app.
3. **`feature/design-tickets`:** Consulta de tickets and Entregas: one search field, paging, rows that open the ticket.
4. **`feature/design-prendas`:** Control prendas and Inventario.
5. **`feature/design-precios`:** Precios and Productos: paging, search, phone layout.
6. **Polish:** empty states, loading placeholders, the Dashboard's next step.

## Questions for the developer
Answered on 2026-12-17 ([spec](specs/2026-12-17-design-audit.md)):
1. ~~Touchscreen or tablet at the counter?~~ Yes: touch first (C11).
2. ~~Should Cerrar caja stay in Ventas › Caja?~~ Yes, as it is.
3. ~~Is the order right?~~ Yes.
