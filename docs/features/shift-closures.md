# Historial de cortes, Corte Z report and Corte X

## What it does
Under **Navegación**, the **Operaciones** group has two pages (developer's decision, 2026-12-17):
- **Caja / Turnos** (`/shifts`): the open shift like the reference: the cards Tickets, Venta, Cobrado and Efectivo, the **Turno abierto** card (cajero, apertura, fondo inicial, sucursal) with the **Desglose del turno** down to the efectivo esperado, and the buttons **Corte X** and **Corte Z — Cerrar turno**. The Corte Z uses the last count saved in Ventas › Caja, where the shift is also opened ([shifts](shifts.md)).
- **Historial de cortes** (`/shifts/history`): the log (bitácora) of the branch's closed shifts, 20 per page. Each row has three buttons:
- **Ver** (eye): the Corte Z report in a dialog
- **Imprimir** (printer): the same report, with the browser's print window (or "Guardar como PDF")
- **Archivo**: saves the report as an HTML file that opens without 7Pos

**Corte X** is a partial summary of the open shift: the shift **stays open**. It can be printed.

An **Admin** chooses the branch at the top right of both pages; everyone else sees their own branch.

Sources: the developer's reference screens and the client's sample "Cierre de Caja - Leones" (2026-12-04); the Caja / Turnos, Corte X, Corte Z and Historial de cortes screens (2026-12-17).

## Rules

**The log** (`ShiftReportService.ListClosuresAsync`)
1. Only the **closed** shifts of one branch, newest close first, **20 per page**. Under the table: "1–20 de 57" and the page numbers (‹ 1 2 3 … ›). A page out of range shows the nearest one.
2. Each row: **Turno** (folio, who opened and, if different, who closed), **Apertura / cierre**, **Fondo** (opening cash), payments by method (**Efectivo**, **Tarjeta**, **Otros** = Link), **Declaración** (the cash counted at the close) and **Diferencia** (cash, and card when the terminal was counted). Abonos and receivables are in the report (Ver).
3. Receivables are computed **as of the close** ([ADR 0007](../decisions/0007-store-facts-derive-totals.md), [receivables](receivables.md)), so an old closure never changes.
4. The folio is `Z-` + local close date + the start of the shift's id (`Z-20261204-3F2A1`). It is only for people and file names.
5. Closures can't be changed: the page has no edit.
6. Only active branch staff (Cashier, Manager, Admin); Marketing can't. Each one sees **their own branch**; an **Admin** chooses any branch (the selector appears with more than one active branch).

**The report** (`ShiftReportService.GetReportAsync`), following the client's sample
7. **Resumen de venta:** tickets and garments created in the shift, venta total, cobrado total (every payment in the shift), cobro venta inicial (payments on the shift's own tickets), saldo pendiente, fondo inicial, depósitos (efectivo and tarjeta) and retiros.
8. **Abonos recibidos:** payments on tickets of earlier shifts: total, how many, how many tickets, and by efectivo / tarjeta / otros.
9. **Indicadores del turno:** ventas brutas (subtotal), descuentos, ventas netas, total tickets, ticket promedio, prendas por ticket, **notas canceladas** (tickets of the shift that are cancelled) and **clientes nuevos** (guests whose first ticket anywhere is in this shift).
10. **Histórico de la sucursal:** the branch's tickets from the start up to the close: tickets, garments, ticket promedio, prendas por ticket.
11. **Cuentas por cobrar**, **Cuadre** (expected, counted and difference for cash and for card, and the bills counted), **pagos por método**, **por naturaleza**, **tarjetas por tipo y marca**, **depósitos** and **retiros** ([shifts](shifts.md)).
12. Sales counts leave out cancelled tickets.
13. **Only closed shifts** have a Corte Z report. An Admin can open the report of any branch's closed shift.

**Corte X** (`ShiftReportService.GetCorteXAsync`)
14. The same numbers as the report, for the **open shift so far**: tickets, venta, cobrado, fondo inicial, efectivo, tarjeta, otros, retiros, depósitos and the **efectivo esperado**. The **shift stays open**, and nothing about it changes.
15. Its printed sheet is the Corte Z sheet titled "Corte X", without counted amounts or differences (they are compared at the close).
16. Each Corte X is recorded in the audit log (`CORTE_X`: shift, tickets, venta, expected cash and card), with who took it. Just looking at Caja / Turnos is not recorded (`GetOpenReportAsync`).
17. Same access as the log: branch staff for their branch, an Admin for any branch. Without an open shift there is no Corte X.

## Edge cases
- **No closures yet:** the page says so.
- **Corte X while someone closes the shift:** if the shift was closed in between, Caja / Turnos reloads and shows it closed.
- **An Admin looks at another branch's open shift:** read-only, with its Corte X. Counting, deposits, withdrawals and Corte Z happen in that branch.
- **A shift with no sales:** the report shows zeros and "Sin movimientos".
- **Card payments from before card details were asked:** "Sin detalle".

## Differences from the client's sample
- **Shifts closed before the counts existed** show "Sin conteo" for the card.
- **Prendas por entregar, prendas con retraso, prom. tickets por día:** they need the garment lifecycle and a promised date; left out.
- **"CxC pendiente del día" vs "CxC nueva generada":** we show one number, what this shift's tickets still owed at the close.
- The sample's turno code (`TRN…`) is not shown; the opening and closing users are.

## Code
- Rules: [`ShiftReportService`](../../src/SevenPos.Core/Cash/ShiftReportService.cs)
- Tests: [`ShiftReportServiceTests`](../../tests/SevenPos.Core.Tests/ShiftReportServiceTests.cs)
- Screens: [`CashShifts.razor`](../../src/SevenPos.UI/Cash/CashShifts.razor) (`/shifts`, Caja / Turnos), [`CashClosures.razor`](../../src/SevenPos.UI/Cash/CashClosures.razor) (`/shifts/history`, Historial de cortes), [`CorteReport`](../../src/SevenPos.UI/Cash/CorteReport.razor) (Corte Z, or Corte X for an open shift), [`CorteXDialog`](../../src/SevenPos.UI/Cash/CorteXDialog.razor), [`CashBranchSelect`](../../src/SevenPos.UI/Cash/CashBranchSelect.razor), [`Paginator`](../../src/SevenPos.UI/Shared/Paginator.razor); the file is saved by [`download.js`](../../src/SevenPos.UI/wwwroot/download.js)
- How the file is made: the server renders `CorteReport` to HTML with .NET's `HtmlRenderer` (like React's `renderToString`), and the browser saves it. That's why `CorteReport` keeps its styles in a `<style>` block instead of scoped CSS.

## Not built yet (from the Caja reference screens)
- **Generar último archivo** (a shortcut to the newest closure's file).
