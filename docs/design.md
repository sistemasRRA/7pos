# Design

How 7Pos looks, and where each decision lives. The redesign goes by parts, each its own branch from `dev` (see CLAUDE.md): **side menu + tokens** (done), **Nueva venta with the shared components** (done), **Pagos** (done), **shared pieces** (done: page header, filter bar, one button and message style, touch sizes), then one screen at a time. What is left, page by page and in order, is in the [design audit](design-audit.md) (2026-12-17).

## Sources
- **Brand:** 7Clean's colors and fonts, read from the stylesheet of [7clean.mx](https://www.7clean.mx) (2026-12-10). The white logo is the site's footer logo (`wwwroot/brand/7clean-white.png`).
- **Layout:** the "Vendorin – POS Dashboard UI Kit" from the Figma Community, shared as screenshots: a full-width top bar, a light side menu with icons and section titles, white cards on a light grey page. We follow its layout only; no asset of the kit is copied.

## Tokens (`src/SevenPos.UI/wwwroot/tokens.css`)
Every color, size, radius, shadow and duration is a CSS variable. Components use the variables, never raw hex values: since dark mode (2026-12-17) no stylesheet has a raw color, except the Corte sheet, which prints the same everywhere.

| Token | Value | Use |
|---|---|---|
| `--color-primary` | #1874A7 (7Clean blue) | fills: top bar, primary buttons, selected chips (white text on it) |
| `--color-primary-text` | #1874A7, #7CC0EA in dark mode | blue **text** and links. Use it, not `--color-primary`, for `color:` |
| `--color-primary-strong` | #135F89 | text on the light-blue highlight |
| `--color-primary-border`, `--color-success-border`, `--color-warning-border`, `--color-danger-border` | | the border of a `-soft` box (price card, messages) |
| `--color-on-primary` / `--color-on-accent` | white / dark green | text and knobs on a blue / green fill |
| `--color-overlay` | | behind a dialog or side panel |
| `--color-accent` | #98BF2E (7Clean green) | the active item's edge, avatar, accents. **Never text**: 2.1:1 on white |
| `--color-success / warning / danger` | darker green, orange, red | text and icons that carry a state; each has a `-soft` background |
| `--color-text` / `--color-text-muted` | #18212C / #586474 | body text / secondary text (6:1 on white) |
| `--color-text-subtle` | #7A8594 | only non-text: icons beside a label, placeholders |
| `--font-sans` | Inter | everything |
| `--font-brand` | Bebas Neue | brand touches only: "POS" next to the logo, the section name in the top bar |

Every text color pair was checked to be at least 4.5:1 (WCAG AA).

## Light and dark mode
- **The button:** a moon (or sun) in the top bar, left of the user menu (`Layout/ThemeToggle`). It switches at once and is saved **in this browser** (`localStorage`, key `7pos-theme`), so each counter's device keeps its own. The first time, the app follows the device's setting.
- **No flash:** a small script in the `<head>` of `App.razor` sets `data-theme` on `<html>` before the page draws. `wwwroot/theme.js` is what the button calls. The script also runs on Blazor's `enhancedload`: a refresh without a session redirects to `/login` by enhanced navigation, which replaces the attributes of `<html>` and would drop the mode.
- **The colors:** `tokens.css` has a second set of values under `:root[data-theme="dark"]`. Only the tokens change, so a component that uses tokens is already dark-ready; **a raw color in a stylesheet breaks dark mode**. Every dark text pair was checked at 4.5:1 too. `color-scheme` follows the theme, so date pickers and scrollbars match.
- **Blue:** no single blue is both a fill under white text and readable text on a dark surface, so fills use `--color-primary` and text uses `--color-primary-text`.
- **Paper stays white:** the dark values apply on screen only (`@media screen`), so printing is always black on white. The Corte X / Z sheet stays white on screen too, like the paper it is.

## Fonts and icons
- **Inter** (variable) and **Bebas Neue**, both SIL Open Font License, served from `wwwroot/fonts` (no Google Fonts request). Licenses are next to the files.
- **Lucide** icons (ISC license), outline, 2px stroke. `Shared/Icons.cs` holds the ones we use; `<Icon Name="cart" />` draws one. To add an icon, copy the shapes inside its `<svg>` from the `lucide-static` package into `Icons.cs`.
- An icon next to visible text is decorative (hidden from screen readers). An icon alone needs `Label`.

## Touch first
The counters have a touchscreen or tablet ([spec 2026-12-17](specs/2026-12-17-design-audit.md)):
- Everything you tap (buttons, icon buttons, chips, the segmented control, menu items, page numbers, the labels of checkboxes) is at least **44px** tall, with at least 8px between targets.
- Nothing depends on hover. A tooltip only repeats what the screen already says.
- Screenshots are checked at desktop, tablet (768–1024px) and phone width.

## Shared components
- **`Shared/PageHeader`**: the top of every page. It shows the icon (the same as the page's menu item) and the title on the left, and the page's actions on the right (its one main button, a branch chooser, the steps of Nueva venta). Usage: `<PageHeader Title="Usuarios" Icon="user"><button class="primary">…</button></PageHeader>`. A page has **one** primary (blue) button; other actions are `secondary` (white).
- **`Shared/FilterBar`**: the filters above a list, in one row (the search first and widest, then the selects and checks, then the count "12 de 137"). It wraps on narrow screens. Usage: `<FilterBar Count="…">` with each field in a `<label class="field">`; the search field also gets `search`.
- **`wwwroot/components.css`** (global, loaded after `base.css`): buttons (`button.primary`, `.secondary`, `.danger`, `.link`, `.icon-only`, sizes `.large` and `.block`), fields (`.field`, `input.input`, `.input-icon` for a search box), chips (`.chips` + `button.chip`, selected with `aria-pressed` or, in a radio group, `aria-checked`), the segmented control (`.segmented`, selected with `aria-selected`), `.card`, `.badge`, and messages (`.hint`, `.notice`, `.success`, `.error`). Like Tailwind's `@layer components`: one class name, the same look everywhere.
- **Paging (`Shared/Paginator`): every table shows 10 rows per page, long or short** (developer's decision, 2026-12-17). Under the table: "1–10 de 57" and the page numbers. The page size is `Paging.PageSize` in Core. Lists that grow every day (Consulta de tickets, Entregas, Por cobrar, Control prendas, Inventario, Entregadas, Historial de cortes) page **in the database**: the service takes a `page`, returns one page and the total, and clamps a page past the end to the last one. Everything else pages **on screen**: `rows.TakePage(_page)` in the loop and `<Paginator Page="Paging.Clamp(_page, rows.Count)" …>` under the table. A filter or search change goes back to page 1. Only fixed summaries (the two rows of Cerrar caja) have no paginator.
- **Tables:** `<div class="table-card card"><table class="table">`, with `num` on number cells. A row that opens something has `clickable` and a link or button inside, so the keyboard can reach it. Columns marked `wide-only` (per page) hide below 900px.
- **Badges:** `.badge` plus `badge-success`, `badge-warning`, `badge-danger` or `badge-neutral`. (Not `.success`: that is the message style.) `Tickets/StatusBadge` picks the color of a ticket's status.
- **Tabs** (`Shared/TabBar`): underlined, like the kit. **Stat cards** (`Shared/StatCard` in a `StatRow`): label, big number, a tone color.
- `.mono` for codes (order numbers, garment labels).
- Pages don't restyle buttons or messages in their own CSS: a page's scoped CSS beats these globals, so a local copy would bring back an old look. A page may set a size or margin for its layout.
- **`Shared/SidePanel`**: a panel that slides in from the right over the page (title, subtitle, close button, scrolling body, optional fixed footer). Escape closes it. Used for a garment's options in Nueva venta.
- **Category icons** (`Tickets/CategoryIcons.cs`): each catalog category has a Lucide icon (shirt, bed, sofa…), used on the product cards and chips until there are product photos.

## Nueva venta (`/tickets/new`)
Follows a "point of sale" layout: the catalog on the left, the ticket always visible on the right.
- **Prendas:** service line as a segmented control, a search box, category chips ("Todas" groups the grid by category), and big product cards (icon, name, price, "×n" when it is already on the ticket). Tapping a card opens its options in the side panel: chips per modifier group, the price breakdown, the quantity and "Agregar al ticket · $total".
- **Ticket panel** (`Tickets/TicketPanel`): the customer, the lines, the totals and "Continuar a cobrar". On the Cobrar step it stays on the right, read-only.
- **Cobrar:** the payment form (`Cash/PaymentForm`, also used in Pagos → Cobrar) has two columns: "¿Cómo paga?" (method tiles with icons, methods not available yet listed as "Próximamente", Naturaleza as a segmented control, card type and brand as chips) and the amount (a large field, "Todo" / "Mitad" chips, "Recibido en efectivo", the change in green). One wide main button shows the amount: "Crear ticket · $178.00".
- Amounts are typed in text fields with a numeric keypad (`inputmode="decimal"`), so they always show "89.00", whatever the computer's regional settings; "89,50" is accepted too.
- A stepper (Cliente → Prendas → Cobrar) sits in the page header.
- Below 1200px the ticket panel moves under the catalog and a fixed bar at the bottom shows the total and "Continuar".

## Pagos (`/pay`, `/receivables`)
- **Cobrar:** a search card (order number, folio or phone) and the results as a table with status and saldo ("Pagado" badge or the amount owed in red). An open ticket shows the payment form on the left and the ticket on the right (`TicketDetails` + `PaymentList`, sticky). After a payment, a green message with the change to hand back; a paid ticket shows "Ticket pagado" and "Solicitar factura".
- **Por cobrar:** stat cards (saldo pendiente, tickets con saldo, the oldest in days) and the table of tickets that owe.
- `TicketDetails` (order number, folio, status, guest, garments with labels, totals) and `PaymentList` (each payment with its method icon, then the balance) are also on the "Ticket creado" screen of Nueva venta.

## Control prendas (`/garments`)
- Stat cards (Recepción, Lavado, Armado), a search card for the marcador (scanned or typed; Enter searches, so a scanner works), and the table "Prendas en proceso".
- One button per step, as in the reference: a green → (to Lavado), a green box (to Armado) and a blue ↻ (back one step). An Armado garment shows a green "Lista para entregar" badge instead of a forward button.
- To Armado opens a dialog with the garment's facts (`GarmentFacts`) and the check "Confirmo que la prenda está lista para entregar"; Confirmar stays disabled until it is checked. ↻ also asks first.
- Status badges: Recepción blue, Lavado grey, Armado green.

## Entregas: Confirmar entrega
- The dialog: four fact cards (Ticket, Cliente, Prendas armadas "n de m", Saldo), then one of three states:
  - **Owes:** a red message and **Cobrar $X**.
  - **Not all Armado:** an orange message with the count and a link to Control prendas.
  - **Ready:** the "Al confirmar…" note, **Nombre de quien recibe**, the check, and a green **Confirmar entrega**, enabled when both are filled.
- The ticket status badges: Recibido blue, En proceso grey, Listo para entregar green. The rest of the Entregas page keeps its look until its design branch.

## Rules
1. One primary color (blue) for actions; green is an accent, not a text color.
2. Click targets are at least 44px high (menu items, top bar buttons).
3. Keyboard: every control shows a focus ring (`:focus-visible`), and "Saltar al contenido" jumps over the menu.
4. Motion is short (120–200ms) and turns off with the system's "reduce motion" setting.
5. Amounts use tabular numbers, so they line up in columns.
6. Screens from 1024px wide show the side menu; smaller screens open it as a drawer from the top bar. A menu group (Prendas) opens in place, with its items indented under it and a chevron that turns.

## Checking a page
`tools/ui-screenshots.ps1` takes desktop and phone screenshots of any pages with headless Chrome (instructions at the top of the file). Use it before asking for the manual check.

## Credits
- Brand assets: 7Clean.
- Layout reference: Vendorin – POS Dashboard UI Kit (Figma Community).
- Inter by Rasmus Andersson, Bebas Neue by Dharma Type (OFL 1.1); Lucide icons (ISC).
