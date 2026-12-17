# 0016 · Lists AA, B and C follow list A by a fixed amount

- **Status:** Accepted
- **Date:** 2026-12-10

## Context
Marketing has four price lists: A, AA, B and C. Each branch sells from the list of its area. Until now each list stored its own prices. The 2026 PDFs give all four prices only for Tintorería, so branches on AA, B or C could not sell Planchado or 7PLUS.

The client's rule ([spec, 2026-12-10](../specs/2026-12-10-price-list-rule.md)) is that list A is the normal price and the other lists move from it: **AA +$10, B −$10, C −$20**. It applies to every product, with no exceptions, and the amounts are fixed.

## Decision
- `PriceList.Tier` (A, AA, B, C) says which client list a list is. The database allows **one active list per tier**.
- **Only list A stores prices** (`PriceListItem`). The price of a product in AA, B or C is the list A price plus the tier's amount (`PriceTiers.Adjustment`). The same applies to scheduled prices and to the history.
- Changing a price in AA, B or C is refused (`DerivedList`). A list A price must be **more than $20**, so list C stays above $0 (`PriceTooLow`).
- The amounts live in the code, not in a table, because the client said they are fixed.
- The importer stores only the `list_a` column. A value in another column that does not follow the rule is reported and ignored.
- The migration sets each list's tier from its name and deletes the stored AA, B and C prices. They followed the rule already, so no branch's prices change.

## Alternatives considered
- **Store the four prices, filled from A by the rule.** Every price change would write four rows, and a manual change in B would break the rule silently. Deriving keeps one source.
- **Amounts in a table that Marketing edits.** More flexible, but the client asked for fixed amounts. Moving them to a table later is a small change: `PriceTiers.Adjustment` is the only place that reads them.
- **Allow exceptions per product.** The client said the rule always applies.

## Consequences
- A list A change updates all four lists at once, also when it is scheduled.
- Tickets already created keep their frozen prices.
- Extras with a percentage follow the derived price ([ADR 0012](0012-percentage-modifiers-on-list-price.md)). Fixed-amount extras cost the same in every list (question for the client in the spec).
- Changing an amount needs a new version of the app.
