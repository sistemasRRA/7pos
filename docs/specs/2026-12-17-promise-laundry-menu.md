# Promise times, laundry by the kilo, and the menu (2026-12-17)

## Source
Feedback passed on by the developer:

> tiempo de promesa 24 horas urgente 48 a 72 horas del proceso de la ropa
> except seven plus se van a 20 dias maximo Tambien puede cambiar la fecha maxima
>
> lavanderia 1k 69 pesos minimo 6
>
> remove operaciones and link the pago

Then, about Operaciones:

> yea remove all the operaciones tab and the pages

Then, asked about the link, the minimum and the 48 to 72 hours:

> remove the link the pago is not longer nesesario
>
> yes the lavanderia the minium is 6kg but if it for example if it is 6.0000111 you are going to charge the 1k extra eventhough is not 1 kg
>
> de 48 to 72 is a standar

Then, after trying it (about Lavandería):

> also it must be 6kg if it lower you can go to pay page.
>
> also i thing the prices of it change like in the list of A AA, B, C

Then, with a screenshot of the Editar Sucursal Demo pop-up:

> in the precios remoe the bottom that have sucursales we don{t need them
>
> it is unncesary to siguiente so we can select or remove the services that it have, we can leave it in 1

Then, with a screenshot of the **Entrega** box (day and time) in Cobrar:

> this is unncesesary is something hat they have as rule/promise

## Our interpretation
1. **Operaciones is removed** (built): the menu group and its two pages, Caja / Turnos (with Corte X) and Historial de cortes. The shift is opened, counted and closed in Ventas › Caja, which shows the Corte Z and prints it. Nothing is deleted from the database, and the rules stay in `ShiftReportService` ([shift closures](../features/shift-closures.md)).
2. **"Link the pago"** is no longer needed.
3. **Promise times** (built, [delivery promise](../features/delivery-promise.md)): an urgent ticket is promised in **24 hours**. **48 to 72 hours is the standard for every service**, and 7PLUS takes **20 days at most**. The maximum is per service and can be changed in Admin › Servicios. This answers questions 1 and 4 of the [delivery promise](2026-12-17-delivery-promise.md) and changes its point 5: a standard promise can now be over 48 hours, so the notice needs a new limit.
4. **Lavandería by the kilo** (built, [pricing](../features/pricing.md)): **$69 per kilo, minimum 6 kilos**. We read "you can go to pay page" as "you **can't**": with less than 6 kg the sale can't continue. Any fraction pays a whole kilo more: 6.0000111 kg pays 7 ($483). The price follows the lists like any product: A $69, AA $79, B $59, C $49. It replaces the $59 and 3 kilos of the [2026 list](2026-11-26-modifier-groups-and-full-list-a.md).
5. **Precios has no Sucursales section, and the branch pop-up is one step** (built): the data and the services are on the same form, saved with one Guardar. Mercadotecnia used that section to change a branch's services and lists; now only Admin can, in Sucursales.
6. **The promise is a rule, not a choice** (built): the Entrega box is removed from Cobrar, and the system sets the promised time when the ticket is created: the first time from 48 hours, the last one within 24 hours if it is urgent, and the last one within the maximum for 7PLUS. This replaces the client's point "Programar entrega al recibir el pedido por horas" as a choice of the cashier; the four times (9, 12, 15 and 18 h) stay.

**Our assumptions, until the client answers:** a ticket has one date, the one of its slowest garment; an urgent 7PLUS is also 24 hours; every day of the week counts; and one load is one bag with one label.

## Questions for the client (Spanish, ready to send)

> **Promesa de entrega**
> 1. **Domingos y festivos:** ¿se puede prometer una entrega en domingo o en día festivo?
> 2. **Ticket con varios servicios:** si lleva una camisa y una prenda 7Plus, ¿todo se entrega en la fecha más larga o cada prenda tiene su fecha?
> 3. **7Plus urgente:** ¿también se promete en 24 horas?
> 4. **Notificación:** si un pedido normal puede tardar 72 horas, ¿se avisa al pasar de 48 horas o solo al pasar de 72?
>
> **Lavandería por kilo**
> 5. **Etiquetas:** ¿una por bolsa, o una por prenda?
