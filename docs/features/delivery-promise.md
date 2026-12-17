# Delivery promise

## What it does
Every new ticket is promised for a **day and time**. It is a **rule**: the system works it out when the ticket is created and nobody chooses it ([developer's decision, 2026-12-17](../specs/2026-12-17-promise-laundry-menu.md)). The ticket, Consulta de tickets, Entregas and the Dashboard show or use that date.

Sources: the client's points and the developer's answers ([delivery promise](../specs/2026-12-17-delivery-promise.md), [promise times](../specs/2026-12-17-promise-laundry-menu.md)).

## Rules

**When** (`DeliveryPromise`)
1. The times are **9:00, 12:00, 15:00 and 18:00**, Mexico City time, every day of the week.
2. **Standard:** from **48 to 72 hours** after the ticket is received, both included. The promise is the **first** of those times.
3. **Urgent:** a garment with an option of the **Urgente** category is promised within **24 hours**. The promise is the **last** time in those 24 hours.
4. **Longer services:** each service has an **Entrega máxima** in days. The standard is 3 (72 hours); **7PLUS has 20**. With more than 3, the promise is the **last time within the maximum**.
5. A ticket has **one date**, so it waits for its slowest garment. It is urgent only if **all** its garments are.
6. An urgent garment of a longer service (7PLUS) is also promised in 24 hours.

**On the ticket** (`TicketService.CreateAsync`)
7. The promise is saved on the ticket when it is created, counted from that moment. The result screen and the ticket show it as **Entrega prometida**.
8. Paying the rest later doesn't change the promise. It can't be changed after the ticket is created.

**Entrega máxima** (Admin › Servicios, `CatalogAdminService`)
9. Admin and Mercadotecnia change it, from 3 to 90 days. The change is in the audit log (`SERVICE_UPDATED`) and applies to new tickets only.

**Dashboard** ([dashboard](dashboard.md))
10. A ticket **keeps the promise** when it is handed over at or before its promised time. Tickets from before this feature have no promised time and keep the old 48 hours.

## Edge cases
- **A ticket received late in the day** is promised for the next time after 48 hours: received Thursday at 18:30, Sunday at 9:00.
- **The Urgente category is renamed:** its options stop counting as urgent, because the rule looks for that name.

## Code
- Rules: [`DeliveryPromise`](../../src/SevenPos.Core/Tickets/DeliveryPromise.cs), `Ticket.PromisedAtUtc`, `ServiceLine.MaxPromiseDays`
- Tests: [`DeliveryPromiseTests`](../../tests/SevenPos.Core.Tests/DeliveryPromiseTests.cs), and the promise tests in `TicketServiceTests`, `CatalogAdminServiceTests` and `DashboardServiceTests`
- Screens: [`TicketDetails`](../../src/SevenPos.UI/Tickets/TicketDetails.razor) (Entrega prometida), [`ServiceAdmin`](../../src/SevenPos.UI/Catalog/ServiceAdmin.razor) (Entrega máxima)
- Migration: `PromiseAndKilos`

## Not built yet
- The notice to the Admin, the delivery time per ticket and its average, and the daily production list ([spec](../specs/2026-12-17-delivery-promise.md), parts 3 to 5).

## Open questions
In the [spec](../specs/2026-12-17-promise-laundry-menu.md#questions-for-the-client-spanish-ready-to-send): Sundays and holidays, mixed tickets, urgent 7PLUS, and the limit for the notice.
