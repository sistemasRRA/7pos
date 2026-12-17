# Dashboard (2026-12-17)

## Source
The developer, with four reference screens of a **Dashboard** for one branch ("Leones"):

> okay i think we are in the last step of the proyecto. we are going to do a dashbaord. it is going to be in navegacion also
>
> to be honest i have never build a dashbaord, so i will leave this to you.

This brings back the Dashboard that was taken out of the menu on 2026-12-10 ([roadmap](../roadmap.md)).

## What the reference screens show
- At the top right, a **branch selector** ("Leones").
- Two large cards:
  - **Ventas Netas Históricas** $13,878.15, with "31 tickets · 2 clientes · $447.68 ticket promedio".
  - **Prendas** 94, with "90 entregadas · 4 activas · $147.64 promedio por prenda".
- Four small cards: **Ticket promedio**, **Prendas por ticket**, **Ticket por cliente** and **Recurrencia** (50%).
- A list of four items: **Promesa de marca 48hrs** (0%), **Prendas por entregar** (0), **Prendas con retraso** (4 de 4) and **Cuentas por cobrar** ($136.00).
- **Hoy** ("Operación del día"): Ventas brutas, Descuentos, Ventas netas, Tickets, Ticket promedio, Prendas por ticket, Notas canceladas, and Cobrado histórico.
- **Indicadores comerciales** ("Desde día 1"): Clientes, Clientes nuevos, Clientes recurrentes, Penetración / 10,000, Promedio tickets por día, Precio promedio por prenda, Descuentos acumulados and Tickets con promoción.
- Four charts:
  - **Ventas por Día**: bars.
  - **Métodos de Pago**: a donut.
  - **Top Servicios**: a ranked list with bars (Tintorería 56, Planchado 15, Sastrería 11, 7Plus 6…).
  - **Estatus de Tickets**: a donut.
- **Últimos Tickets**: Folio, Fecha, Invitado, Prendas, Total and Estatus.

## Our interpretation
The figures are read from the tickets, garments and payments that already exist. Nothing new is stored. Unless a figure says otherwise, it counts the branch's tickets that are **not cancelled**, from the first one ("Desde día 1"), and days are Mexico City calendar days.

- **Where it is:** **Navegación › Dashboard** (`/dashboard`), first in the group.
  - Branch staff (Cajero, Gerente) see their own branch.
  - Administrador and Mercadotecnia choose any branch.
- **Ventas netas históricas:** the sum of the tickets' totals (after discounts).
  - Under it: the tickets, the distinct customers, and the average ticket (net sales ÷ tickets).
- **Prendas:** the garments of those tickets, split into **entregadas** (status Entregada) and **activas** (any other status).
  - Under it: the **promedio por prenda** (net sales ÷ garments).
- **Small cards:**
  - **Ticket promedio**.
  - **Prendas por ticket**.
  - **Ticket por cliente**: the average a customer has spent (net sales ÷ customers).
  - **Recurrencia**: the share of customers with two or more tickets.
- **Promesa de marca 48hrs:** of the tickets already delivered, the share that was delivered within 48 hours of being received.
- **Prendas por entregar:** the garments of tickets marked **Listo** (ready, waiting for the customer).
- **Prendas con retraso:** active garments whose ticket was received more than 48 hours ago and is not yet ready, "out of" all active garments. There is no promised date per ticket yet, so 48 hours is the promise for every ticket.
- **Cuentas por cobrar:** what the branch's tickets still owe (as in Pagos).
- **Hoy:**
  - Ventas brutas (before discounts), Descuentos, Ventas netas, Tickets, Ticket promedio and Prendas por ticket, for the tickets received today.
  - **Notas canceladas:** today's cancelled tickets.
  - **Cobrado hoy:** the payments taken today. The reference says "Cobrado histórico" here; all-time collections go with the historical figures instead, so the "Hoy" section only shows today.
- **Indicadores comerciales:**
  - **Clientes**.
  - **Clientes nuevos:** customers whose first ticket was this month.
  - **Clientes recurrentes:** customers with two or more tickets.
  - **Promedio tickets por día:** tickets ÷ days since the first ticket.
  - **Precio promedio por prenda**.
  - **Descuentos acumulados**.
  - **Tickets con promoción**.
  - **Cobrado histórico** goes here as well.
  - **Penetración / 10,000** is not shown: it needs the population of the area (question 3).
- **Ventas por día:** net sales on each of the last 14 days, with days without sales at zero.
- **Métodos de pago:** what was collected by method (Efectivo, Tarjeta, Monedero, Link de pago), from the first payment on.
- **Top servicios:** garments per service (Tintorería, Planchado…), the largest first.
- **Estatus de tickets:** how many tickets are in each status, cancelled included.
- **Últimos tickets:** the 8 most recent tickets, cancelled included, with their status.
- **Charts are drawn by the page itself** (bars and donuts in plain HTML and SVG), with no chart library. Each chart shows its numbers as text as well, so it can be read without the colors.

## Questions for the client (Spanish, ready to send)

> **Dashboard**
> 1. **Promesa de marca 48 hrs:** ¿las 48 horas se cuentan desde que se recibe el ticket hasta que se entrega al cliente, o hasta que está listo? ¿Todos los servicios tienen la misma promesa (por ejemplo, sastrería o 7Plus pueden tardar más)?
> 2. **Prendas con retraso:** ¿una prenda tiene retraso cuando pasaron las 48 horas y todavía no está lista? ¿O cuando el ticket trae una fecha de entrega prometida? Si cada ticket debe tener su fecha prometida, ¿quién la captura en Nueva venta?
> 3. **Penetración / 10,000:** ¿cómo se calcula? ¿Es clientes por cada 10,000 habitantes de la zona? ¿De dónde sale la población de cada sucursal?
> 4. **Ticket por cliente:** ¿es lo que gasta en promedio cada cliente (ventas ÷ clientes) o cuántos tickets tiene cada cliente (tickets ÷ clientes)?
> 5. **Clientes nuevos:** ¿son los clientes cuyo primer ticket fue este mes, hoy, o en otro periodo?
> 6. **Recurrencia:** ¿un cliente recurrente es el que tiene dos tickets o más desde el inicio, o el que regresó en los últimos 30, 60 o 90 días?
> 7. ¿Quién puede ver el Dashboard? Por ahora lo ven todos: cajero y gerente ven su sucursal; administración y mercadotecnia eligen cualquiera. ¿Se necesita una vista de **todas las sucursales juntas**?
