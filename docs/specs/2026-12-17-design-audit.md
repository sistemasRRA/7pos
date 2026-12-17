# Design audit: the developer's answers (2026-12-17)

## Source
The [design audit](../design-audit.md) asked three questions: whether the branches use a touchscreen or tablet, whether "Cerrar caja" stays in Ventas › Caja, and whether the suggested order of design branches is right. The developer:

> yes it supoes that it would have a touchscreen or table so we can think of that.
>
> cerrar caja stay as it is
>
> no we finish as far as iknow

## Our interpretation
- **Touch first.** The counter is expected to have a touchscreen or tablet, so every redesigned screen follows these rules:
  - Buttons, rows that open something, and other things to tap are at least **44px** tall.
  - Things to tap are at least 8px apart.
  - Nothing depends on hover: a tooltip is extra information, never the only way to see something.
  - The tablet layout (768–1024px) is checked with screenshots, as well as desktop and phone.
- **Cerrar caja stays** in Ventas › Caja as it is, next to the Corte Z in Operaciones › Caja / Turnos. The Caja redesign keeps it and only fixes how it looks (the shared button style).
- **The order stays as suggested.** No other page is more urgent: design-shared, then Caja, Consulta de tickets + Entregas, Control prendas + Inventario, Precios + Productos, and the polish.
