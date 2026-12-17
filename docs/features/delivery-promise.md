# Delivery promise

## What it does
Every new ticket is promised for a **day and time**. In Nueva venta, the **Cobrar** step shows **Entrega** above the payment: the system proposes a time, and the cashier can pick another one within the limits. The ticket, Consulta de tickets, Entregas and the Dashboard show or use that date.

Sources: the client's points and the developer's answers ([delivery promise](../specs/2026-12-17-delivery-promise.md), [promise times](../specs/2026-12-17-promise-laundry-menu.md)).

## Rules

**When** (`DeliveryPromise`)
1. The times are **9:00, 12:00, 15:00 and 18:00**, Mexico City time, every day of the week.
2. **Standard:** from **48 to 72 hours** after the ticket is received, both included. The first time is proposed.
3. **Urgent:** a garment with an option of the **Urgente** category is promised within **24 hours**. The last time in those 24 hours is proposed.
4. **Longer services:** each service has an **Entrega máxima** in days. The standard is 3 (72 hours); **7PLUS has 20**. With more than 3, the cashier can pick from 48 hours up to the maximum, and the **maximum is proposed**.
5. A ticket has **one date**, so it waits for its slowest garment. It is urgent only if **all** its garments are.
6. An urgent garment of a longer service (7PLUS) is also promised in 24 hours.

**On the ticket** (`TicketService.CreateAsync`)
7. The server works out the times again and refuses any other (`InvalidPromise`). Without a chosen time, the ticket gets the proposed one.
8. Paying the rest later doesn't change the promise. It can't be changed after the ticket is created.

**Entrega máxima** (Admin › Servicios, `CatalogAdminService`)
9. Admin and Mercadotecnia change it, from 3 to 90 days. The change is in the audit log (`SERVICE_UPDATED`) and applies to new tickets only.

**Dashboard** ([dashboard](dashboard.md))
10. A ticket **keeps the promise** when it is handed over at or before its promised time. Tickets from before this feature have no promised time and keep the old 48 hours.

## Edge cases
- **The time passes while the cashier is charging** (a 48-hour time at 8:59, the ticket at 9:01): the ticket is refused with a message, and Entrega shows the times that are still possible.
- **The garments change after choosing a time:** the choice stays if it is still possible; if not, the proposed time replaces it.
- **The Urgente category is renamed:** its options stop counting as urgent, because the rule looks for that name.

## Code
- Rules: [`DeliveryPromise`](../../src/SevenPos.Core/Tickets/DeliveryPromise.cs), `Ticket.PromisedAtUtc`, `ServiceLine.MaxPromiseDays`
- Tests: [`DeliveryPromiseTests`](../../tests/SevenPos.Core.Tests/DeliveryPromiseTests.cs), and the promise tests in `TicketServiceTests`, `CatalogAdminServiceTests` and `DashboardServiceTests`
- Screens: [`PromisePicker`](../../src/SevenPos.UI/Tickets/PromisePicker.razor) in Nueva venta, [`ServiceAdmin`](../../src/SevenPos.UI/Catalog/ServiceAdmin.razor)
- Migration: `PromiseAndKilos`

## Not built yet
- The notice to the Admin, the delivery time per ticket and its average, and the daily production list ([spec](../specs/2026-12-17-delivery-promise.md), parts 3 to 5).

## Open questions
In the [spec](../specs/2026-12-17-promise-laundry-menu.md#questions-for-the-client-spanish-ready-to-send): Sundays and holidays, mixed tickets, urgent 7PLUS, and the limit for the notice.
