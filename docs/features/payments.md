# Payments (advance and settlement)

## What it does
The customer can pay **part or all** of a ticket when it is created (an **advance**, cobro anticipado), and the rest later, usually at pickup (a **settlement**, liquidación), from the **Cobrar** page. Today the branch accepts **cash and card**. Every payment comes into the branch's **open shift**, so it shows up in that shift's close (Corte Z), and the ticket's **balance** always equals its total minus what was paid.

## Rules

**Any payment** (`PaymentService`, `TicketService`)
1. Only branch staff (Cashier, Manager, Admin) take payments; Marketing cannot. The role is read from the database.
2. Accepted methods: **cash, card and payment link** (Link). Wallet is listed under the methods as "Próximamente" and refused: it needs the guest's balance (Phase 3).
   - **Card:** the **type** (Crédito / Débito) and the **brand** (Visa, Mastercard, American Express) are required. Nothing is preselected, so the cashier reads them from the card or the terminal's slip. Other methods never store them; the database refuses card details on a payment that is not by card (`ck_payments_card_details_only_for_cards`).
   - **Link:** recorded once the customer has paid the link. 7Pos doesn't check it with the provider.
   - Card and link money is not in the drawer: only cash counts in the expected cash.
3. An amount is more than $0, in whole cents (no $10.005). The database also refuses $0 or less (`ck_payments_amount_positive`).
4. A payment needs the branch's **open shift** and is recorded on it, with who received it and when.
5. A payment lowers `Ticket.BalanceDue` **in the same transaction**, so the balance never disagrees with the payments.
6. Each payment is audited as `PAYMENT_RECEIVED` (ticket, folio, amount, method, card type and brand, naturaleza, balance after).
7. **Naturaleza** (`PaymentType`): the cashier chooses **Anticipo** or **Liquidación** for every payment. It starts on Anticipo in the wizard and on Liquidación in Cobrar.

**When the ticket is created: advance** (`TicketService.CreateAsync`, `NewTicket.Advance`)
8. Optional: any amount up to the ticket's **total** (paying everything is allowed). Without an advance the customer owes the whole total and no shift is needed. The client wants an advance **recommended, not required**: on "Sin pago ahora" the wizard reminds the cashier ([receivables](receivables.md)).
9. The ticket, its advance and the shift lock are **one transaction**: if the advance is refused (no open shift, above the total…), nothing is saved.

**Later: settlement** (`PaymentService.PayAsync`, page Cobrar)
10. The cashier finds the ticket by **order number** (any case), **folio** (with or without zeros) or the **customer's phone** (`TicketService.FindAsync`), only among the branch's own tickets.
11. Any amount up to the **balance**.
12. Tickets of another branch and cancelled tickets cannot be paid.

**Cash and change**
13. For cash, the cashier may type what the customer hands over (**Recibido**), and optionally the bills and coins; the screen shows the **change**. Both are stored on the payment (`CashReceived`, `ReceivedBills`) and listed in Caja → Efectivo. Recibido is never less than the amount, has whole cents, and the bills (when given) add up to it. Only the amount paid counts in the drawer; the change goes back out. The database refuses Recibido on a payment that isn't cash, or below the amount.

**Concurrency**
14. Two terminals paying the same ticket run one after the other (the ticket row is locked `FOR UPDATE`), so together they can never pay more than the balance.
15. A payment holds the shift row `FOR SHARE`; the close (`FOR UPDATE`) waits for it, and a payment that waited for a close finds no open shift. No payment can land on a closed shift.

**Other currencies**
- With active currencies (Admin › Monedas), the form shows a **Moneda** choice and the amount converted, for reference. The payment is still recorded in pesos ([currencies](currencies.md)).

## Edge cases
- **Drawer closed in the wizard:** the payment section says so and starts on "Sin pago ahora"; the ticket can still be created without a payment.
- **Prices changed between the preview and saving** so the advance is now above the total: "El anticipo es mayor que el total del ticket."
- **Someone paid the ticket on another terminal:** "El monto es mayor que el saldo…", and the page reloads the balance.
- **Fully paid ticket:** Cobrar shows "Ticket pagado" (and "Pagado por completo" in the ticket) with no payment form.
- **An all-digit order number** (possible: "23456789") is searched as a folio and as an order number.

## Code
- Model: [`Payment`](../../src/SevenPos.Core/Cash/Payment.cs), [`Ticket`](../../src/SevenPos.Core/Tickets/Ticket.cs) (`BalanceDue`)
- Rules: [`PaymentService`](../../src/SevenPos.Core/Cash/PaymentService.cs), [`TicketService`](../../src/SevenPos.Core/Tickets/TicketService.cs) (advance, `FindAsync`)
- Tests: [`PaymentServiceTests`](../../tests/SevenPos.Core.Tests/PaymentServiceTests.cs), [`TicketServiceTests`](../../tests/SevenPos.Core.Tests/TicketServiceTests.cs), [`DatabaseTests`](../../tests/SevenPos.Core.Tests/DatabaseTests.cs)
- Screens: [`CollectPayment.razor`](../../src/SevenPos.UI/Cash/CollectPayment.razor) (`/pay`, "Cobrar"), [`PaymentForm`](../../src/SevenPos.UI/Cash/PaymentForm.razor), [`PaymentList`](../../src/SevenPos.UI/Cash/PaymentList.razor), [`TicketWizard.razor`](../../src/SevenPos.UI/Tickets/TicketWizard.razor), [`TicketDetails`](../../src/SevenPos.UI/Tickets/TicketDetails.razor)

## Not built yet
- Refunds and cancelling a payment (and who authorizes them).
- Card authorization number and last 4 digits.
- Wallet (Phase 3), and checking payment links with the provider; discounts from promotions (1b).
- Printing the ticket with its payments.

## Open questions (for the client)
Answered on 2026-11-28 ([answers](../specs/2026-11-28-advance-and-receivables.md)):
- **Minimum advance:** none. The advance is **recommended, not required**, and $0 is still allowed.
- **Paid in full before delivery:** yes. Nothing is delivered while the ticket owes money (enforced when delivery is built).

Decided on 2026-12-04 (the developer's reference screens):
- **Anticipo or liquidación** for a payment between drop-off and pickup: the cashier chooses it for every payment.

Still open:
1. For card: besides the type and brand, do we record the terminal's **authorization number** or the last 4 digits?
2. Can a ticket be **paid in another branch** (franchise clearing is Phase 3)? Today: only in its own branch.
