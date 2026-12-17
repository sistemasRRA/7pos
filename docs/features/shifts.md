# Shifts (cash drawer: open, withdrawals, Corte Z)

## What it does
Each branch has one cash drawer. A cashier **opens the shift** with the cash already in the drawer (fondo inicial). During the shift, **Caja › Caja / Turnos** shows the cards **Tickets, Venta, Cobrado and Efectivo**, the **Turno abierto** card (cajero, apertura, fondo inicial, sucursal) with the **Desglose del turno** down to the efectivo esperado, and the buttons **Corte X** (a partial summary, [shift closures](shift-closures.md)) and **Corte Z — Cerrar turno**. Below are two tabs:
- **Efectivo:** the expected cash, the count by bill and coin, cash deposits, cash payments (with what the customer handed over and the change) and withdrawals
- **Tarjetas:** the expected card amount, the terminal count by type and brand, card deposits (batch closes) and card payments

**Realizar depósito** records cash taken to the bank or a card batch. **Corte Z — Cerrar turno** warns that it closes the shift for good, then closes it with the saved counts and shows the report. The count is **not blind**: the expected amounts and the difference are on screen while counting ([ADR 0015](../decisions/0015-caja-shows-expected-amounts.md)).

[Payments](payments.md) require an open shift, so every peso that comes in belongs to one shift and shows up in its close.

Source: ER rev. 2 (`Cajas_Turnos`, `Salidas de efectivo`), the [client answers](../specs/2026-11-26-client-answers.md#3-cash-withdrawals-appear-in-the-shift-close) and the developer's Caja reference screens (2026-12-04 and 2026-12-17).

## Rules

**Who** (`ShiftService`)
1. Any active branch user (Cashier, Manager, Admin) can open, withdraw from and close the drawer of **their own branch**. Marketing cannot. The role is read from the database, never trusted from the screen.

**Opening**
2. The opening cash is $0 or more.
3. A branch has **at most one open shift**. The database enforces it with a filtered unique index (`ix_shifts_open_per_branch`), so two terminals opening at the same moment cannot both succeed.

**Withdrawals**
4. A withdrawal needs an open shift, an amount greater than $0 and a reason. It records who took the cash and when.
5. A withdrawal can never be more than the cash the drawer should have. Card, Wallet and payment-link money is not in the drawer.
6. Two withdrawals (or a withdrawal and the close) on the same drawer run one after the other: each one locks the shift row (`SELECT … FOR UPDATE`) before checking the cash.

**Expected amounts** (always computed from the rows, never stored as a running total, [ADR 0007](../decisions/0007-store-facts-derive-totals.md))
7. **Expected cash = opening cash + cash payments − withdrawals − cash deposits.** A cash payment counts its amount, never what the customer handed over: the change goes back out.
8. **Expected card = card payments − card deposits.**
9. Both are shown while the shift is open, with the difference against the count on screen ([ADR 0015](../decisions/0015-caja-shows-expected-amounts.md)).

**Counts** (`SaveCashCountAsync`, `SaveCardCountAsync`)
10. **Conteo físico:** how many of each bill and coin ($1000, $500, $200, $100, $50, $20 bills; $10, $5, $2, $1, $0.50 coins). Counts are whole numbers, 0 or more, each value once.
11. **Conteo de terminal:** the batch total for each card type and brand (Crédito / Débito × Visa / Mastercard / American Express), $0 or more in whole cents, each pair once.
12. **Guardar conteo** stores the count on the open shift, replacing the previous one. It can be saved as often as needed until the close.

**Deposits** (`DepositAsync`, "Realizar depósito")
13. **Cash:** the bills and coins taken to the bank, with optional observations. The total must be more than $0 and **never more than the expected cash**. It locks the shift row like a withdrawal, so two deposits can't take more than the drawer has.
14. **Card:** the terminal's batch close by type and brand, more than $0 in total. It lowers the expected card amount. It isn't capped: the terminal may have settled a payment that 7Pos is missing.
15. Each deposit records who made it and when.

**Close (Corte Z)** (`CloseAsync`)
16. **Cerrar caja** shows the counts on screen against the expected amounts, saves both counts, and closes the shift.
17. The close **needs a saved cash count** (it can be all zeros). A missing terminal count counts as $0.
18. It stores the counted cash and card (`CountedCash`, `CountedCard`) and the differences (`CashDifference`, `CardDifference` = counted − expected; negative = short), who closed it and when. After closing, a new shift can be opened.
19. The page then shows the [Corte Z report](shift-closures.md#rules). Every closed shift is kept in **Cierres de caja**.

**Audit**
20. `SHIFT_OPENED` (opening cash), `CASH_WITHDRAWN` (amount, reason), `CASH_COUNT_SAVED` and `CARD_COUNT_SAVED` (total), `DEPOSIT_MADE` (kind, amount) and `SHIFT_CLOSED` (expected, counted and difference, for cash and card).

**Tickets**
21. A new ticket belongs to the branch's open shift (`Ticket.ShiftId`). Without an open shift it has none, and it cannot take an advance.

## Edge cases
- **Shift change during the day:** the outgoing cashier closes (Corte Z) and the incoming one opens a new shift with the cash they find.
- **Someone else closed the drawer** while the page was open: the next action says "La caja ya está cerrada." and the page reloads.
- **Two terminals open at once:** one gets "Alguien más ya abrió la caja de esta sucursal."
- **A count changed after saving:** the screen shows "Guardado" with the time of the last save. Cerrar caja always saves what is on screen first.
- **Switching between Efectivo and Tarjetas** keeps what was typed in both counts.
- **Shifts closed before this change** have no card count: their report and the closures log say "Sin conteo".
- A payment and the close at the same moment: the close waits for the payment, or the payment finds the drawer closed ([payments](payments.md), rule 15).

## Code
- Model: [`Shift`](../../src/SevenPos.Core/Cash/Shift.cs), [`CashWithdrawal`](../../src/SevenPos.Core/Cash/CashWithdrawal.cs), [`Deposit`](../../src/SevenPos.Core/Cash/Deposit.cs), [`BillCount`](../../src/SevenPos.Core/Cash/BillCount.cs) (with the list of denominations), [`CardCount`](../../src/SevenPos.Core/Cash/CardCount.cs), [`Payment`](../../src/SevenPos.Core/Cash/Payment.cs). Counts and deposit details are stored as JSON (`jsonb`) inside their row.
- Rules: [`ShiftService`](../../src/SevenPos.Core/Cash/ShiftService.cs), [`TicketService`](../../src/SevenPos.Core/Tickets/TicketService.cs) (shift link)
- Tests: [`ShiftServiceTests`](../../tests/SevenPos.Core.Tests/ShiftServiceTests.cs), [`TicketServiceTests`](../../tests/SevenPos.Core.Tests/TicketServiceTests.cs), [`DatabaseTests`](../../tests/SevenPos.Core.Tests/DatabaseTests.cs)
- Screens: [`CashDrawer.razor`](../../src/SevenPos.UI/Cash/CashDrawer.razor) (`/cash` Efectivo, `/cash/cards` Tarjetas) with [`CashTab`](../../src/SevenPos.UI/Cash/CashTab.razor), [`CardTab`](../../src/SevenPos.UI/Cash/CardTab.razor), [`DepositDialog`](../../src/SevenPos.UI/Cash/DepositDialog.razor), [`CloseShiftDialog`](../../src/SevenPos.UI/Cash/CloseShiftDialog.razor), [`BillCounter`](../../src/SevenPos.UI/Cash/BillCounter.razor), [`CardCounter`](../../src/SevenPos.UI/Cash/CardCounter.razor), [`Withdrawals.razor`](../../src/SevenPos.UI/Cash/Withdrawals.razor)

## Not built yet
- **A suggested deposit:** how much cash to take to the bank (open question 1). Today the cashier types the bills.
- Emailing the close report to `Branch.AlertEmails`. (Earlier closures can be seen, printed and saved in [Cierres de caja](shift-closures.md).)

## Open questions (for the client)
1. **Deposit formula:** is it counted cash − opening cash (the opening cash stays in the drawer for the next day), or all of the counted cash? Today deposits are recorded as the cashier types them.
2. ~~**Corte X:** is it a mid-shift report that does not close the drawer?~~ Answered by the developer's screens (2026-12-17): yes, a partial summary; the shift stays open ([shift closures](shift-closures.md)).
3. **Withdrawals:** does someone have to authorize them (Manager PIN)? Is a signature or receipt photo needed? Is there a maximum?
4. **Who can close:** any cashier of the branch, or only the one who opened the shift (or a Manager)?
5. **Differences:** above what amount should a short or over be reported (for example by email to `AlertEmails`)?
6. **Blind count:** the developer chose to show the expected amounts while counting ([ADR 0015](../decisions/0015-caja-shows-expected-amounts.md)); the question for the client is in that ADR.
7. **Card deposits:** is a "depósito de tarjeta" the terminal's batch close (cierre de lote), as assumed?
