# Delivery promise and daily production (2026-12-17)

## Source
The client, through the developer:

> Pendiente de producción del día (Impresión de lo que se tiene que procesar)
> Tiempo de entrega (calcular el tiempo de entrega que llevan los pedidos de manera individual y una media global)
> Promesa de entrega (que pedidos cumplen con la promesa y el porcentaja de la sucursal)
> Programar entrega al recibir el pedido por horas 9am  12pm  3pm  6pm
> Notificación promesa a mas de 48 hrs (cuando alguien ponga una fecha de entrega mayor a 48 hrs enviar notificación al admin, operaciones y supervisor y al correo del supervisor)

The developer then answered two of our questions (5 and 7 below):

> the promise is the time that we delivery, for now we leave it as a superviser for now and admin of course

Asked whether the supervisor is the branch's Gerente or a new role:

> for now leave it as the admin to use it, we don't have defined all the roles and what they can do and see

This partly answers questions 1 and 2 of the [Dashboard](2026-12-17-dashboard.md): **each ticket gets its own promised date**, chosen when the order is received. Today the Dashboard uses 48 hours after receipt for every ticket ([feature doc](../features/dashboard.md)).

## Our interpretation
Five parts. The order matters, because parts 2, 3 and 5 need the promised date of part 4.

1. **Programar entrega** (first; **changed the same day:** the cashier no longer picks it, [the promise is a rule](2026-12-17-promise-laundry-menu.md)): in Nueva venta's last step, **Cobrar**, next to the payment and before **Crear ticket**, the cashier picks a **delivery date** and one of four **times: 9:00, 12:00, 15:00 or 18:00** (the developer's reading: "the moment they pay they can select the hour of the promise"). It is picked even when the ticket is created without an advance, because every ticket needs a promise; paying the rest later in Cobrar does not change it. It is stored on the ticket as its **promised date** (`Ticket.PromisedAtUtc`), shown on the ticket, in Consulta de tickets and in Entregas.
2. **Promesa de entrega:** a ticket **meets the promise** when it is **delivered to the customer** (Confirmar entrega) **at or before** its promised date, not when it is ready (developer's answer). A ticket picked up late counts as not met. The branch's percentage is the tickets that met it out of the delivered tickets with a promised date. It replaces the Dashboard's fixed 48 hours; tickets from before this change keep the 48-hour rule.
   **Prendas con retraso** then means: the promised date has passed and the garment is not yet delivered.
3. **Tiempo de entrega:** for each ticket, the time from receiving it to delivering it (or until now, if it is not delivered yet), and the **average** for the branch. Shown in hours and days, for example "1 d 6 h". The average counts delivered tickets only, in the period chosen.
4. **Pendiente de producción del día:** a printable list (Imprimir or Guardar PDF, like the Corte X) of the garments that **still have to be processed** to meet today's and tomorrow's promised dates: those in **Recepción** or **Lavado**, grouped by service and product, with the label (marcador), the folio and the promised time.
5. **Notificación de promesa a más de 48 hrs:** when a ticket is created with a promised date **more than 48 hours** after it is received, **only the Admin** is notified, for now (developer's answers). The client asked for the supervisor and operaciones too, but the roles and what each one can see are not defined yet, so they come later. Nothing is blocked: the sale goes ahead.
   - On screen, a notice for the Admin.
   - By email, to the Admin's email in Usuarios. Sending email needs part 3 of [Config. Caja](2026-12-17-config-caja.md) (the client's Google Workspace), so the email comes after that.

## Questions for the client (Spanish, ready to send)

> **Programar entrega**
> 1. **Fecha más próxima:** ¿cuál es el horario más próximo que se puede elegir? Por ejemplo, un pedido recibido a las 11:00, ¿puede entregarse hoy a las 18:00, o el mínimo es el día siguiente? ¿Hay servicios que tardan más (sastrería, 7Plus, pieles)?
> 2. **Días:** ¿se entregan pedidos en domingo o en días festivos? ¿Todas las sucursales tienen los mismos horarios (9, 12, 15 y 18 h)?
> 3. **Cambios:** ¿se puede cambiar la fecha de entrega después de crear el ticket? Si sí, ¿quién puede hacerlo y la promesa se mide contra la fecha original o la nueva?
> 4. **Obligatorio:** ¿el cajero siempre debe elegir fecha y hora, o el sistema propone una (por ejemplo, 48 horas después a la hora más cercana)?
>
> **Promesa y tiempo de entrega**
> ~~5. **Cumplir la promesa:** ¿el pedido cumple cuando se entrega al cliente o cuando queda listo?~~ Answered by the developer: when it is delivered to the customer.
> 6. **Tiempo de entrega:** ¿se mide desde que se recibe el pedido hasta que se entrega al cliente, o hasta que está listo? ¿Se cuentan solo horas hábiles o el tiempo corrido?
>
> **Notificación a más de 48 horas**
> ~~7. **Destinatarios.**~~ Answered by the developer: only the Admin, for now, until the roles (supervisor, operaciones) and what each can see are defined.
> 8. **Qué hace la notificación:** ¿solo avisa, o alguien debe autorizar la fecha? ¿El cajero debe escribir el motivo?
>
> **Pendiente de producción del día**
> 9. **Qué incluye:** ¿las prendas que deben entregarse hoy, hoy y mañana, o todo lo pendiente? ¿Agrupado por servicio, por prenda o por hora de entrega?
> 10. **Quién lo imprime y cuándo:** ¿la sucursal al abrir, la planta, o los dos? ¿Se imprime en la impresora de tickets (80 mm) o en hoja carta?
