# 0018 · Shared modifiers

- **Status:** Accepted (the step order is to confirm with the client, [question 2](../specs/2026-12-11-catalog-admin.md#questions-for-the-client-spanish-ready-to-send))
- **Date:** 2026-12-11
- **Supersedes in part:** [0014](0014-service-lines-and-modifier-groups.md) (modifier groups no longer belong to a service line)

## Context
ADR 0014 gave every service line its own modifier groups and options, so Tintorería, Planchado and 7PLUS each have a "Lino +15%". The developer wants the Modificadores screen of the reference: one "Lino +15%", with the services it applies to ("Aplica a") and the products that offer it ([spec](../specs/2026-12-11-catalog-admin.md)). In today's data the copies have the same values in every line. Their step numbers differ (Almidón is step 3 in Planchado and 6 in Tintorería), but every line asks its groups in the same relative order.

## Decision
- A `ModifierGroup` (the screen's **Categoría**: Tamaño, Textil…) is shared by all services. Its `SortOrder` is one step order for every service; a service only asks the categories its products offer.
- A `Modifier` is one option, shared too. `ModifierServiceLine` lists the services it **applies to**.
- `ProductModifier` still says which options each product offers (ADR 0014). A product may offer only options that apply to its service. Taking a service out of "Aplica a" takes the option off that service's products.
- The migration merges the copies by category and option name, and moves product assignments and sold garments to the merged option. The charge each garment paid is stored on the garment, so no ticket changes.
- The importer creates categories and options once, and adds each line to their "Aplica a".

## Alternatives considered
- **Keep the copies and show them merged on screen:** no migration, but one edit would have to change several rows, and the copies could drift apart.
- **A step order per service:** not needed for today's lines, where the relative order is the same. It can be added if the client wants different orders (7shoes).

## Consequences
- Changing "Lino" from 15% to 20% changes it in every service it applies to, from the next sale.
- The migration can't be undone automatically: going back would need to split the options again.
- 7shoes, when imported, asks its categories in the shared order unless the client asks otherwise.
