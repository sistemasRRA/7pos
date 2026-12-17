# Currencies (Monedas)

## What it does
The **Admin** keeps one list, for the whole system, of the foreign currencies a customer may pay in (USD, EUR, CAD…), each with an **exchange rate typed by hand**, in pesos per unit. Prices and payments stay **in pesos**. In **Cobrar** (and in the payment step of Nueva venta), the cashier chooses the customer's **Moneda** and the screen shows the amount converted, for example $178.00 at 17.92 = **US$9.93**. The developer asked for this on 2026-12-17 ([spec](../specs/2026-12-17-operations.md)).

How a foreign payment is actually **recorded** (change, the drawer, the Corte, cards, rounding, invoices) waits for the client's answers ⏸. Until then the converted amount is **for reference**, and the payment is recorded in pesos.

## Rules

**Who** (`CurrencyService`)
1. Only an **active Admin** adds, edits, deactivates or reactivates a currency. Everyone who takes payments sees the active ones.

**A currency**
2. Its **code** is the 3 letters of ISO 4217 (USD, EUR, CAD). Typed lowercase it is stored uppercase. It is unique, inactive currencies included, and it **never changes**. **MXN** cannot be added: the peso is the base, with rate 1, and is not stored.
3. **Nombre**: 2 to 40 characters. **Símbolo**: 1 to 5 characters, shown before the amount ("US$", "€", "C$"). **Tipo de cambio**: pesos per unit, more than 0, up to 100,000, with **up to 4 decimals** (17.9234).
4. The Admin can change the name, symbol and rate. A **new rate** also updates **Actualizado** (the rate's date); changing only the name keeps it. On the Monedas page an active currency whose rate is more than **7 days** old gets a **Revisar** badge.
5. A currency can be **deactivated** (Cobrar stops offering it) and **reactivated**. It is never deleted.
6. Monedas lists the peso first as the base, then the active currencies, then the inactive ones, each group by code. Cobrar offers the active ones by code.

**Converting** (`CurrencyService.Convert`)
7. Amount in pesos ÷ rate, **rounded to cents**, half away from zero: $1,234.56 at 17.92 = US$68.89; $0.45 at 18 = US$0.03. How the client rounds (US$68.89 or US$69) is question 5 below.
8. Cobrar shows the **Moneda** choice only when there is at least one active currency. It converts the **Monto a cobrar** and says that the payment is recorded in pesos.

**Audit**
9. `CURRENCY_CREATED`, `CURRENCY_UPDATED` (old and new name, symbol and rate), `CURRENCY_DEACTIVATED`, `CURRENCY_REACTIVATED`, with the Admin and their branch. Saving without changes records nothing.

## Edge cases
- **The rate changes while a cashier has Cobrar open:** the screen keeps the rate it loaded; reopening the ticket loads the new one. The payment is in pesos, so nothing is recorded wrong.
- **A currency is deactivated while Cobrar is open:** the same; it disappears on the next ticket.
- **Development data:** a sample dollar (USD, 17.92) is added once. If the Admin deactivates it, it stays off.

## Code
- Rules: [`CurrencyService`](../../src/SevenPos.Core/Cash/CurrencyService.cs), [`Currency`](../../src/SevenPos.Core/Cash/Currency.cs)
- Tests: [`CurrencyServiceTests`](../../tests/SevenPos.Core.Tests/CurrencyServiceTests.cs), the seed in [`DatabaseTests`](../../tests/SevenPos.Core.Tests/DatabaseTests.cs)
- Screens: [`CurrencyAdmin.razor`](../../src/SevenPos.UI/Cash/CurrencyAdmin.razor) (`/admin/currencies`, Admin › Operación › "Monedas": a table with Código, Moneda, Tipo de cambio, Actualizado, Estado and a pop-up to add or edit), [`PaymentForm.razor`](../../src/SevenPos.UI/Cash/PaymentForm.razor) (the "Moneda" choice in Cobrar and in Nueva venta)

## Not built yet
- **Recording a payment in another currency** ⏸: the amount received in dollars, the change, the drawer and the Corte by currency.
- The **language** switch of the reference's "POS idioma/moneda": every screen is in Spanish (team decision).
- A rate per branch: the developer chose one list for the whole system.
- Rates fetched automatically (Banxico): they are typed by hand.

## Open questions (for the client)
The six questions in the [spec](../specs/2026-12-17-operations.md#questions-for-the-client-spanish-ready-to-send): change in pesos or dollars, dollars in the drawer and the Corte, cards in dollars, who updates the rate and how often, rounding, and invoices in dollars.
