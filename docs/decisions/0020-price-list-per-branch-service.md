# 0020 · A price list per service in each branch

- **Status:** Accepted
- **Date:** 2026-12-17

## Context
Until now a branch sold from **one** price list, the list of the area where it is located (`Branch.PriceListId`, [ADR 0011](0011-only-marketing-controls-catalog-and-prices.md), [ADR 0017](0017-admin-and-marketing-edit-the-catalog.md)). The developer's reference screen of Sucursales shows each branch's services with a list each ("Tintorería → Lista AA", "Planchado → Lista AA"), and they asked that each branch choose its services, with a price list per service ([spec](../specs/2026-12-17-operations.md)).

## Decision
- A branch has **branch services** (`BranchServiceLine`): one row per service it offers, each with the **price list** that service sells from. At most one active row per branch and service.
- A branch sells a product only if it offers the product's **service**, and that service's list has a price for the product. A branch with no services sells nothing, as a branch without a list did before.
- `Branch.PriceListId` is removed. The migration gives every branch that had a list one row per active service, with that list, so every branch keeps selling exactly what it sold.
- Nueva venta and the ticket server read prices the same way (`PriceListService.GetBranchCatalogAsync`), so the price shown is the price charged.
- Admin and Mercadotecnia (catalog editors, ADR 0017) set a branch's services and lists; every change is audited. Admin does it in the Sucursales pop-up, Mercadotecnia in Precios. (Update, 2026-12-17: the Precios section was removed, so only Admin has a screen for it; the rule is unchanged.)
- A new service is offered by no branch until someone adds it to the branch.

## Alternatives considered
- **Keep one list per branch and only choose the services:** simpler, but not what the developer asked for: a branch could not sell Tintorería from list AA and Planchado from list B.
- **Store the list on each product per branch:** far more rows to manage, and the client's lists are by zone and service, not by product.

## Consequences
- The catalog query joins products to the branch's services; a product of a service the branch doesn't offer disappears from Nueva venta and is refused by the server.
- Adding a service to the catalog means also adding it to the branches that should sell it.
- Precios no longer has "the list of a branch": it shows each branch's services and lists.
