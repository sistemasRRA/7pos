# Client specifications

The original requirement documents from the client. They are **inputs, not the source of truth for the code**: see [ADR 0006](../decisions/0006-specs-as-guide.md) for how they are used, and the [glossary](../glossary.md) for how their terms map to code names.

| File | Content |
|---|---|
| `BD y ER 7Pos 2.0.pdf` | First database schema and ER diagram (all modules) |
| `Brief tecnico 7Pos 2.0.pdf` | Technical brief: modules, stack, features of every app |
| `7Pos V4 · Modelo ER.html` | ER revision 2: phases, promotions/coupons/loyalty engine (open in a browser) |
| [2026-11-26-client-answers.md](2026-11-26-client-answers.md) | Client answers on IVA, prices, cash withdrawals and status history, with our interpretation |
| [2026-11-26-modifiers-discounts-price-lists.md](2026-11-26-modifiers-discounts-price-lists.md) | Percentages on the list price, no manual discounts, and Marketing's 2026 price lists |
| `MKT Lista Precios 2026 A / AA / B / C Simplificada.pdf` | Marketing's price lists (the full A has every service line); transcribed to [price-lists-2026.csv](2026-11-26-price-lists-2026.csv) and [modifiers-2026.csv](2026-11-26-modifiers-2026.csv) |
| [2026-11-26-modifier-groups-and-full-list-a.md](2026-11-26-modifier-groups-and-full-list-a.md) | Modifier groups (order, one option per group, assigned per product) and the full list A |
| [2026-11-27-garment-lifecycle-questions.md](2026-11-27-garment-lifecycle-questions.md) | Questions on the garment status history, in Spanish, ready to send (not answered yet) |
| [2026-11-28-advance-and-receivables.md](2026-11-28-advance-and-receivables.md) | Advance only recommended, nothing delivered until paid, accounts receivable in the Corte, and cancellation with double approval (on hold) |
| [2026-12-10-price-list-rule.md](2026-12-10-price-list-rule.md) | Lists AA, B and C are list A +$10, −$10 and −$20, for every product |
| [2026-12-11-control-prendas.md](2026-12-11-control-prendas.md) | Notes and reference screens for Control prendas, Confirmar entrega and delivered garments, with questions |
| [2026-12-11-catalog-admin.md](2026-12-11-catalog-admin.md) | Catalog admin from reference screens: Servicios, Productos, shared Modificadores and Texturas, with questions |
| [2026-12-15-promotions-and-coupons.md](2026-12-15-promotions-and-coupons.md) | Promociones and Cupones from reference screens, the Admin sections, and Precios on hold, with questions |
| [2026-12-16-choosing-promotions.md](2026-12-16-choosing-promotions.md) | The cashier selects promotions or types a code in Nueva venta; each promotion once per customer, with questions |
| [2026-12-17-operations.md](2026-12-17-operations.md) | Operación: Sucursales with a price list per service, Usuarios by branch with search, and Monedas, with questions on paying in other currencies |
| [2026-12-17-config-caja.md](2026-12-17-config-caja.md) | Config. Caja from reference screens: ticket settings per branch (logo, details, printers, contracts, markers), printing and email notifications later, with questions |
| [2026-12-17-delivery-promise.md](2026-12-17-delivery-promise.md) | The client's five points: a delivery slot per ticket (9, 12, 15, 18 h), the promise and delivery time per branch, the daily production list, and a notice over 48 hours, with questions |
| [2026-12-17-promise-laundry-menu.md](2026-12-17-promise-laundry-menu.md) | Promise times (24 h urgent, 48 to 72 h standard, 7PLUS 20 days), Lavandería at $69 per kilo with a minimum of 6 kg, and Operaciones removed from the menu, with questions |

When the client sends a new version, add it here with a date or revision number. Do not overwrite the old one, because decisions refer to specific versions.
