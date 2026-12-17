# Config. Caja (2026-12-17)

## Source
The developer, with four reference screens of **Config. Caja**: the tab **Configuración Ticket** (Logo del Ticket, Datos del Negocio, Impresoras, Contratos, Marcadores, and a preview of the printed ticket and marker on the right) and the tab **Notificaciones Caja** (SMTP status, Google Workspace, Reportes por correo, Cola de correos). A branch selector ("Leones") sits at the top right.

> i forgot i need something that is configuracion de cafa it is in the sidebar, down of the navegacion is not part of it
>
> where it say leones is the name of the sucursal
>
> the admin should be able to see all the config caja for each sucursal for now

We proposed three parts, each its own branch (1. Configuración Ticket; 2. printing with QZ Tray; 3. Notificaciones Caja), a **Configuración** heading under Navegación, and asked five questions (business details per branch, reusing the branch's address and phone, contracts per branch and printing several, the marker count per conjunto, and the order). The answer:

> for now just let the admin to see it

The other questions were not answered; we go with the defaults we proposed, written below. Each one can change.

## What the reference screens show
- **Logo del Ticket:** a drop zone with the current logo.
- **Datos del Negocio:** Nombre, RFC, Dirección, Teléfono, Pie de Ticket; **Guardar Datos**.
- **Impresoras:** Perfil ticket ("EPSON TM-T20 / ticket 80 mm", ESC/POS · 42 columnas · logo activo), Perfil marcador ("Xprinter XP-T453B / etiquetas TSPL", TSPL · 100 x 25 mm · letra 10x), Nombre QZ ticket and Nombre QZ marcador; **Guardar Impresoras**, **Conectar QZ**, **Probar Ticket**, **Probar Marcador**.
- **Contratos:** cards with a title, a key ("pieles", "prestacion_servicios", "lavanderia"), the text, and **Servicios aplicables** as chips ("Selecciona uno o varios servicios para este contrato"); **Guardar** and delete per card; **Nuevo Contrato**.
- **Marcadores:** "Imprimir marcadores por prenda" ("Se imprimirá un marcador por cada prenda del ticket con el nombre del cliente, folio y servicio").
- **Preview:** the ticket (logo, business details, folio, date, cashier, branch, printer, customer, garments, totals, estimated delivery, the contract, the footer) and a marker (customer, ticket, service, garment n/total, printer).
- **Notificaciones Caja:** cards SMTP (Listo), Pendientes, Enviados, Errores; Google Workspace (sender, app password, server smtp.gmail.com:465, an Apps Script bridge URL and token); Reportes por correo (Prendas pendientes por entregar, Estimado de insumos, Procesar cola); Cola de correos (Fecha, Tipo, Destino, Asunto, Estatus).

## Our interpretation
- **Where:** a new heading **Configuración** under Navegación in the side menu, with **Config. Caja**. Only an **Admin** sees it, for now; branch staff and Mercadotecnia don't.
- **Per branch:** everything on the page belongs to the branch chosen at the top right (it starts on the Admin's own branch).
- **Three parts, one branch each, in this order:**
  1. **Configuración Ticket** (this branch): logo, business details, footer, the printer profiles and QZ names (saved only), contracts with their services, the marker switch, and the preview.
  2. **Printing:** Conectar QZ, Probar Ticket and Probar Marcador, and printing the ticket and markers from Nueva venta and Consulta de tickets. Needs QZ Tray installed on each branch's computer.
  3. **Notificaciones Caja:** the email queue and reports. Needs the client's Google Workspace credentials.
- **Defaults for the unanswered questions:**
  - **Nombre and RFC are per branch** (a franchise may have its own RFC). The RFC is optional and, when given, must be a valid RFC.
  - **Dirección and Teléfono are the branch's own** (Sucursales): editing them here changes the branch, one source of truth.
  - **Contracts are per branch.** A service belongs to **at most one contract** in a branch, so a ticket knows which text to print; a ticket with services from two contracts prints both (part 2).
  - **Marcadores:** only the switch, one marker per garment. The number of markers per conjunto stays open (question 5 of [Control prendas](2026-12-11-control-prendas.md)).
- **Not built:** the contract's key ("pieles"): the title identifies it. The tab Notificaciones Caja is hidden until part 3.

## Questions for the client (Spanish, ready to send)

> **Config. Caja**
> 1. **Nombre y RFC del ticket:** ¿cada sucursal (franquicia) tiene su propio nombre comercial y RFC, o son los mismos para todas?
> 2. **Contratos:** ¿cada sucursal tiene sus propios contratos, o son los mismos para todas? Si un ticket tiene servicios de dos contratos (por ejemplo Tintorería y Lavandería), ¿se imprimen los dos?
> 3. **Marcadores por conjunto:** ¿un Traje 2 piezas imprime 2 marcadores? ¿Dónde se define cuántos: en el producto o en Config. Caja?
> 4. **Impresoras:** ¿todas las sucursales usan la Epson TM-T20 (80 mm) para tickets y la Xprinter XP-T453B para marcadores, o hay otros modelos?
> 5. **Quién configura:** por ahora solo el Administrador. ¿El gerente de la sucursal debe poder cambiar algo (por ejemplo, el nombre de la impresora)?
