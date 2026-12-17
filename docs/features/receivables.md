# Accounts receivable (cuentas por cobrar)

## What it does
A ticket that still owes money is an **account receivable**. The **Por cobrar** page lists the branch's receivables with their total, and the **shift close (Corte Z)** shows how much the shift's tickets left pending and the branch's historical total, so the business always knows how much it is owed. The client asked for this on 2026-11-28 ([answers](../specs/2026-11-28-advance-and-receivables.md)), along with two rules: the advance is **recommended, not required**, and **nothing is delivered until the ticket is fully paid**.

Receivables are **not stored separately**. They are read from the tickets and their payments ([ADR 0007](../decisions/0007-store-facts-derive-totals.md)), so they can never disagree with them.

## Rules

**What counts** (`ReceivablesService`)
1. A receivable is a ticket of the branch that is **not cancelled** and has `BalanceDue > 0`. Tickets of other branches and cancelled tickets never count.
2. A ticket stays receivable **until it is paid or cancelled**. There is no overdue limit (cancelling with double approval is on hold, see the answers).

**Por cobrar page** (`GetForBranchAsync`)
3. It lists the receivables of the **user's branch**, oldest first, **10 per page**, with folio, order number, customer, phone, date, total, paid and balance. The cards (the total of all balances, how many tickets, the oldest) count every page.
4. **Days owed** are calendar days in Mexico City since the ticket was created: a ticket from today is 0, one from 23:00 yesterday is 1.
5. Only active branch staff (Cashier, Manager, Admin) can see it; Marketing cannot.
6. Tapping a ticket opens it in **Cobrar** (`/pay?ticket={id}`), only if it belongs to the user's branch.

**Corte Z** (`ShiftSummary.Receivables`)
7. **Pending from this shift:** what the tickets created in this shift (`Ticket.ShiftId`) still owed at the close, and how many.
8. **Collected from older tickets:** payments taken in this shift for tickets created outside it.
9. **Branch total outstanding (historical):** what all the branch's tickets created up to the close still owed at the close, and how many.
10. All three are computed **as of the close**: a ticket's balance at that moment is its total minus the payments made until then. A closed Corte keeps its numbers when its tickets are paid later.

**Advance** (ticket wizard)
11. When the cashier chooses "Sin pago ahora", the wizard reminds them that the customer will owe the whole total and that an advance should be taken. It does not block them.

## Edge cases
- **Ticket created with the drawer closed:** it has no shift, so it never appears in a shift's "pending from this shift". It still counts in the branch total and in Por cobrar.
- **A shift's ticket paid later in the same shift:** it no longer owes at the close, so it is not pending.
- **Corte of an open shift:** the numbers are computed as of now; the Caja page only shows them after the close.
- **Delivery:** "nothing is delivered until paid" is enforced by Confirmar entrega ([deliveries](deliveries.md)).

## Code
- Rules: [`ReceivablesService`](../../src/SevenPos.Core/Cash/ReceivablesService.cs), [`ShiftService.GetSummaryAsync`](../../src/SevenPos.Core/Cash/ShiftService.cs)
- Tests: [`ReceivablesServiceTests`](../../tests/SevenPos.Core.Tests/ReceivablesServiceTests.cs)
- Screens: [`Receivables.razor`](../../src/SevenPos.UI/Cash/Receivables.razor) (`/receivables`, "Por cobrar"), [`CashDrawer.razor`](../../src/SevenPos.UI/Cash/CashDrawer.razor) (Corte Z), [`CollectPayment.razor`](../../src/SevenPos.UI/Cash/CollectPayment.razor), [`PaymentForm`](../../src/SevenPos.UI/Cash/PaymentForm.razor)

## Open questions
1. **Cancellation with double approval** (Administración approves what Operaciones or a facilitador request): on hold, with five follow-up questions in the [answers](../specs/2026-11-28-advance-and-receivables.md#5-cancellation-with-double-approval--on-hold).
2. Should Por cobrar show **all branches** to an Admin or Administración? Today: only the user's branch.
3. Do they want to **filter or sort** Por cobrar (for example, more than 30 days), or export it?
