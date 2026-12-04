# Cierres de caja (closures log and Corte Z report)

## What it does
**Caja → Cierres de caja** is the log (bitácora) of the branch's closed shifts. Each row has three buttons:
- **👁 Ver:** the Corte Z report in a dialog
- **🖨 Imprimir:** the same report, with the browser's print window (or "Guardar como PDF")
- **📄 Archivo:** saves the report as an HTML file that opens without 7Pos

Source: the developer's reference screens and the client's sample "Cierre de Caja - Leones" (2026-12-04).

## Rules

**The log** (`ShiftReportService.ListClosuresAsync`)
1. Only the **closed** shifts of the **user's branch**, newest close first, 20 at a time ("Ver más").
2. Each row: folio, opening (time and who), close (time and who), payments by method (Efectivo, Tarjeta, Otros = Link), **Abonos** (payments on tickets of earlier shifts), **CxC turno** (what this shift's tickets still owed at the close), **CxC total** (what the branch owed at the close) and the cash **difference**.
3. Receivables are computed **as of the close** ([ADR 0007](../decisions/0007-store-facts-derive-totals.md), [receivables](receivables.md)), so an old closure never changes.
4. The folio is `Z-` + local close date + the start of the shift's id (`Z-20261204-3F2A1`). It is only for people and file names.
5. Closures can't be changed: the page has no edit.
6. Only active branch staff (Cashier, Manager, Admin); Marketing can't.

**The report** (`ShiftReportService.GetReportAsync`), following the client's sample
7. **Resumen de venta:** tickets and garments created in the shift, venta total, cobrado total (every payment in the shift), cobro venta inicial (payments on the shift's own tickets), saldo pendiente, fondo inicial and retiros.
8. **Abonos recibidos:** payments on tickets of earlier shifts: total, how many, how many tickets, and by efectivo / tarjeta / otros.
9. **Indicadores del turno:** ventas brutas (subtotal), descuentos, ventas netas, total tickets, ticket promedio, prendas por ticket, **notas canceladas** (tickets of the shift that are cancelled) and **clientes nuevos** (guests whose first ticket anywhere is in this shift).
10. **Histórico de la sucursal:** the branch's tickets from the start up to the close: tickets, garments, ticket promedio, prendas por ticket.
11. **Cuentas por cobrar**, **Cuadre** (expected, counted, difference), **pagos por método**, **por naturaleza**, **tarjetas por tipo y marca** and **retiros**, as in the Corte Z at the close ([shifts](shifts.md)).
12. Sales counts leave out cancelled tickets.
13. **Only closed shifts** have a report: an open shift's report would show the expected cash and break the blind count.

## Edge cases
- **No closures yet:** the page says so.
- **A shift with no sales:** the report shows zeros and "Sin movimientos".
- **Card payments from before card details were asked:** "Sin detalle".

## Differences from the client's sample
- **Depósitos efectivo / tarjeta:** we have **retiros** (withdrawals), not deposits; the deposit formula is still an open client question (roadmap, question 4).
- **Tarjeta esperado / contado / dif. tarjeta:** the close counts only cash today.
- **Prendas por entregar, prendas con retraso, prom. tickets por día:** they need the garment lifecycle and a promised date; left out.
- **"CxC pendiente del día" vs "CxC nueva generada":** we show one number, what this shift's tickets still owed at the close.
- The sample's turno code (`TRN…`) is not shown; the opening and closing users are.

## Code
- Rules: [`ShiftReportService`](../../src/SevenPos.Core/Cash/ShiftReportService.cs)
- Tests: [`ShiftReportServiceTests`](../../tests/SevenPos.Core.Tests/ShiftReportServiceTests.cs)
- Screens: [`CashClosures.razor`](../../src/SevenPos.UI/Cash/CashClosures.razor) (`/cash/closures`), [`CorteReport`](../../src/SevenPos.UI/Cash/CorteReport.razor), [`CashTabs`](../../src/SevenPos.UI/Cash/CashTabs.razor); the file is saved by [`download.js`](../../src/SevenPos.UI/wwwroot/download.js)
- How the file is made: the server renders `CorteReport` to HTML with .NET's `HtmlRenderer` (like React's `renderToString`), and the browser saves it. That's why `CorteReport` keeps its styles in a `<style>` block instead of scoped CSS.

## Not built yet (from the Caja reference screens)
- **Efectivo** tab: counting by denomination (billetes y monedas), the cash payments list with received and change.
- **Tarjetas** tab.
- **Realizar depósito** and "Depósitos realizados": waits for the deposit formula.
- **Generar último archivo** (a shortcut to the newest closure's file).
