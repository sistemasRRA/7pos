# Price list rule: AA, B and C follow list A (2026-12-10)

Relayed by the developer on 2026-12-10, word for word:

> there is something new, do you remember we have diferent list price that is A,B,C,AA? the logic is this. the price is going to depend of this lista A normal price Lista B -10 Lista C -20 Lista AA +10 so for example is something cost 50 in the list b is going to -10 c -20 and AA +10 so the list A is the default and with that the prices changes

Follow-up answers from the developer (same day):
- Products that only had a list A price (Planchado, 7PLUS): **the rule applies to every product**.
- Exceptions per product: **none**, the rule always applies; only list A is edited.
- The amounts: **fixed in the code**.

## Our interpretation
- List A holds the normal price. The other lists are list A plus a fixed amount in pesos: **AA +$10, B −$10, C −$20**. Example: $50 in A is $60 in AA, $40 in B and $30 in C.
- Only list A stores prices. A change in list A (now or scheduled) changes the four lists at once, and the history of AA, B and C is list A's history moved by the amount ([ADR 0016](../decisions/0016-price-lists-follow-list-a.md)).
- The amounts apply to the garment's list price. The extras' percentages apply to that price, as before ([ADR 0012](../decisions/0012-percentage-modifiers-on-list-price.md)): an EDREDON in list C is $215, and Urgente (50%) adds $107.50.
- The 2026 PDFs already follow the rule (every row with four prices does). Branches on AA, B and C now also sell Planchado and 7PLUS.
- So that list C never reaches $0, a list A price must be more than $20.

## Questions for the client (Spanish, ready to send)

> 1. Para que la Lista C no quede en $0 o negativa, el sistema pide que todo precio de la Lista A sea mayor a $20. ¿Hay algún servicio que cueste $20 o menos en la Lista A? Si lo hay, ¿cuánto debe costar en la Lista C?
> 2. Los extras con monto fijo (no porcentaje), ¿cuestan lo mismo en todas las listas, o también suben o bajan $10 / $20?
> 3. Si un día cambian los montos (por ejemplo, Lista B −$15), ¿lo cambian para todos los productos a la vez?
