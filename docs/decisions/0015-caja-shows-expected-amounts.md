# 0015 · The Caja shows the expected amounts while the shift is open

- **Status:** Accepted
- **Date:** 2026-12-04

## Context
The client's ER document asks for a **declaración ciega** (blind count). The cashier counts the cash at the close without seeing how much there should be, and sees the difference only after closing. 7Pos built it that way ([shifts](../features/shifts.md)).

The developer's reference screens for the Caja (2026-12-04) show something different:
- The **Efectivo** and **Tarjetas** tabs show the expected cash and card amounts and the **difference live**, while the cashier types the count by bill and by card.
- The count is saved ("Guardar conteo"), and the close uses it.

The developer chose to follow the screens.

## Decision
The Caja shows the expected cash, the expected card amount and the difference while the shift is open, to every branch user.

The count is no longer blind:
- `Shift.BlindCashCount` becomes `Shift.CountedCash`.
- The count is saved on the shift and can be changed until the close.
- The close uses the last saved count.

The client's documents are a guide ([ADR 0006](0006-specs-as-guide.md)). This change goes to the client as a question (below).

## Alternatives considered
- **Keep the blind count**, and show the expected amounts only to a Manager or Admin. This is safer against a cashier adjusting the count to match. The developer preferred the screens as drawn.
- **Ask the client first, and hide the expected amounts until then.** This delays the screens for a rule that is easy to switch later.

## Consequences
- A cashier can see a shortage before closing and "fix" the count. The record still shows the count, the expected amount and who closed the shift. Every saved count is audited (`CASH_COUNT_SAVED`, `CARD_COUNT_SAVED`).
- Going back to a blind count is a UI change: hide the expected and difference cards for cashiers. No data changes.
- Question for the client (Spanish, ready to send):

  > En la caja, ¿el cajero puede ver el efectivo esperado y la diferencia mientras cuenta, o el conteo debe ser ciego (ver la diferencia solo después de cerrar)? Si es ciego, ¿el gerente sí puede verlo?
