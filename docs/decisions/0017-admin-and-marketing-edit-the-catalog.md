# 0017 · Admin and Marketing edit the catalog and prices

- **Status:** Accepted (to confirm with the client, [question 1](../specs/2026-12-11-catalog-admin.md#questions-for-the-client-spanish-ready-to-send))
- **Date:** 2026-12-11
- **Supersedes:** [0011](0011-only-marketing-controls-catalog-and-prices.md)

## Context
ADR 0011 gave only Marketing the right to create products and set prices, because branch staff abused it. The developer is now building the catalog admin (Servicios, Productos, Modificadores, Texturas) from reference screens, and decided that the **Admin** role edits the catalog too ([spec](../specs/2026-12-11-catalog-admin.md)). The product pop-up includes the price, so editing products means setting prices.

## Decision
- **Catalog editors** are active users with the **Admin** or **Marketing** role. They create, edit and deactivate services, products, modifiers and textures, set prices and assign each branch's price list.
- Branch users (cashier, manager) still **cannot** create items, type a price or override one at the counter. They see the catalog read-only.
- The rest of ADR 0011 stays: a branch sells only what has a price in its list, the POS has no free-price field, and every catalog and price change is written to the audit log.
- The role is read from the database in the Core services, never trusted from the screen.

## Alternatives considered
- **Keep Marketing only:** the developer wants Admin to manage the catalog as well.
- **Admin edits the catalog but not prices:** the product pop-up would need two kinds of users, and Admin could still create a product without a price; one rule is clearer.

## Consequences
- `PriceListService` and the new catalog services share one check for catalog editors.
- The audit log tells who changed what, whichever of the two roles did it.
- If the client says no, only that check changes back to Marketing.
