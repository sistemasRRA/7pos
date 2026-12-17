# Dashboard

## What it does
**Navegación › Dashboard** (`/dashboard`) shows how a branch is doing: what it has sold since its first ticket, today's operation, the delivery promise, what is waiting, four charts and the latest tickets. Nothing is stored for it: every figure is read from the tickets, garments and payments each time the page opens ([spec 2026-12-17](../specs/2026-12-17-dashboard.md)).

## Rules
Unless a rule says otherwise, a figure counts the branch's tickets that are **not cancelled**, from the first one ("desde día 1"). Days are Mexico City calendar days.

1. **Who sees it:** everyone. Cajero and Gerente see their own branch; Administrador and Mercadotecnia choose the branch at the top right. An inactive user, a branch that doesn't exist, or branch staff asking for another branch get nothing.
2. **Ventas netas históricas:** the sum of the tickets' totals (after discounts). Under it: the tickets, the distinct customers and the **ticket promedio** (net sales ÷ tickets).
3. **Prendas:** the garments of those tickets, split into **entregadas** (status Entregada) and **activas** (any other status), with the **promedio por prenda** (net sales ÷ garments).
4. The small cards:
   - **Prendas por ticket**.
   - **Ticket por cliente**: what each customer has spent on average (net sales ÷ customers).
   - **Recurrencia**: the share of customers with two or more tickets.
5. **Promesa de entrega:** of the delivered tickets, the share handed over at or before their promised time ([delivery promise](delivery-promise.md)). Tickets from before promises existed count as promised 48 hours after being received.
6. **Prendas por entregar:** the garments not yet delivered of tickets marked **Listo para entregar**.
7. **Prendas con retraso:** the garments not yet delivered of tickets past their promised time (rule 5) that are still **Recibido** or **En proceso**, "de" all the active garments. The card turns orange, with a warning icon, when there is at least one.
8. **Cuentas por cobrar:** what the branch's tickets still owe (as in [Por cobrar](receivables.md)).
9. **Hoy:** for the tickets received today:
   - Ventas brutas (before discounts), Descuentos, Ventas netas, Tickets, Ticket promedio and Prendas por ticket.
   - **Notas canceladas:** today's cancelled tickets.
   - **Cobrado hoy:** the payments taken today on any of the branch's tickets (voided payments don't count).
10. **Indicadores comerciales:**
    - **Clientes**.
    - **Nuevos este mes:** customers whose first ticket at the branch was this month.
    - **Clientes recurrentes** (rule 4).
    - **Tickets por día:** tickets ÷ days from the first ticket's day to today, both included.
    - **Precio promedio por prenda**.
    - **Descuentos acumulados**.
    - **Tickets con promoción:** tickets with at least one promotion or coupon.
    - **Cobrado histórico:** every payment that is not voided, cancelled tickets included (what was collected, was collected).
11. **Ventas por día:** net sales on each of the last 14 days, oldest first, with days without sales at zero. The best day carries its amount; hovering a bar shows the date, the amount and the tickets; **Ver tabla** lists them all.
12. **Métodos de pago:** what was collected by method since the first payment, every method listed even at zero, as a donut with the total in the middle and a legend with the amount and the share of each.
13. **Top servicios:** garments per service, the largest first: the first six one by one, the rest as "Otros".
14. **Estatus de tickets:** how many tickets are in each status, cancelled included, in the order of the ticket's life.
15. **Últimos tickets:** the 8 most recent tickets, cancelled included: Folio, Fecha, Cliente, Prendas, Total and Estatus.

## Edge cases
- A branch without tickets shows zeros everywhere (no division by zero) and the 14 empty days.
- A ticket received at 23:00 belongs to that day, even though it is already the next day in UTC.
- Payments taken today on older tickets count in **Cobrado hoy**, but their tickets don't count in today's sales.

## Charts
The charts are plain HTML, CSS and SVG, with no chart library:
- Bars use one color (`--chart-bar`), with a light grid.
- The donut uses the categorical slots `--chart-1` to `--chart-4` (tokens.css) in a fixed order, so a payment method always keeps its color. The slots passed the dataviz palette validator for color-vision deficiency.
- Three of the slots are under 3:1 contrast on white. That is why every chart also shows its numbers as text.

## Code
- [`DashboardService`](../../src/SevenPos.Core/Reports/DashboardService.cs) (the `DashboardReport` and its parts)
- [`Dashboard.razor`](../../src/SevenPos.UI/Reports/Dashboard.razor) (the page)
- The charts: [`DailySalesChart`](../../src/SevenPos.UI/Reports/DailySalesChart.razor), [`DonutChart`](../../src/SevenPos.UI/Reports/DonutChart.razor) and [`RankedBars`](../../src/SevenPos.UI/Reports/RankedBars.razor)
- The branch chooser: [`CashBranchSelect`](../../src/SevenPos.UI/Cash/CashBranchSelect.razor), with `IncludeMarketing`
- Tests: [`DashboardServiceTests`](../../tests/SevenPos.Core.Tests/DashboardServiceTests.cs)

## Open questions
Seven questions are open for the client, in the [spec](../specs/2026-12-17-dashboard.md):
- ~~the 48-hour promise and late garments~~ (answered 2026-12-17: each ticket has its own promised date);
- Penetración / 10,000, which is not shown yet;
- Ticket por cliente;
- new and recurring customers;
- who sees the Dashboard, and whether a view of all the branches together is needed.
