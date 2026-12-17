# Operación: Sucursales, Usuarios and currencies (2026-12-17)

## Source
The developer, with eight reference screens of the Admin's **Operación** section: Sucursales (list and the "Nueva Sucursal" pop-up), Usuarios del Sistema (list and the "Nuevo Usuario" pop-up), and POS idioma/moneda (regional settings, "Configuración Cambiaria" with MXN, USD, EUR and CAD, its pop-up, and "Configuración cambiaria por sucursal"):

> now we can start with operaciones
>
> the pop works to create a new sucursal and also edit
>
> what is missing in the pop is to be able to select the services they most be the one that we have in servicios
>
> the 3 ss is for user. it this section i would like to be able to show first all the sucursales and then we can get all the user of that sucursal, however i would like to create a filter where if i put the name/phone/email it would get it
>
> in the last SS i'm not sure if it is working to creat that configuration, because we can just allow all the sistem to be able to chose if they are going to pay in pesos/dollar/eu etc.
>
> also i foget i want to be able to change the prices of the ticket dependes if the user chose to pay with a diferent coin (peso/dolar/eu) etc. the preice is going to be in pesos and they need to convert it in depends of the change they are using

We asked: whether Operación goes before Texturas; whether a branch only chooses the services it offers (all with its one price list) or gets a price list per service, as in the reference ("Tintorería → Lista AA"); whether a user can belong to several branches; and what to do about the reference's roles (Admin Tienda, Supervisor, Superusuario, Root). The answer:

> we have a tab of operaciones that we have user and sucursales.
>
> so there where we are going to workwith with the new tab that i showed to you.
>
> yes for each branch we can choose the services anprices list per services
>
> for the moment leave it as just one

## What the reference screens show
- **Sucursales:** cards Total and Activas; a table with ID (code), Nombre with the phone under it, Dirección, Servicios (canon) as chips "Tintorería → Lista AA", Estado and Acciones. The pop-up "Nueva Sucursal" has Nombre, Dirección, Teléfono, Correo de Sucursal and Correos de Notificaciones (up to 5), and a step indicator (1 Datos), with Siguiente. (Changed the same day: [one step, without Siguiente](2026-12-17-promise-laundry-menu.md).)
- **Usuarios del Sistema:** cards Total, Activos, Root and Superusuarios; a table with ID, Nombre, PIN ("Sin PIN"), Rol, Sucursales (several per user), Estado and Acciones. The pop-up has Nombre Completo, Email, PIN de Acceso (4 dígitos), Rol and Activo.
- **POS idioma/moneda:** the POS language, operating currency, accounting base currency and a manual exchange rate; a list of currency settings (MXN 1, USD 17.92, EUR 19.85, CAD 16.5, each with a language, Activa and an example); and a setting per branch (Heredar global, MXN, USD…).

## Our interpretation
- **Operación goes now**, before Texturas, with three items: **Sucursales**, **Usuarios** and a new **Monedas** page (the reference's "POS idioma/moneda").
- **Sucursales:**
  - The pop-up gains **Dirección**, **Teléfono** and **Correo de la sucursal**, next to the name, code and notification emails it already has.
  - It gains **Servicios**: the branch chooses which services it offers, from Servicios, and **each service has its own price list** (A, AA, B or C). This replaces the one list per branch: a branch sells a product only if it offers the product's service and that service's list has a price for it. See [ADR 0020](../decisions/0020-price-list-per-branch-service.md).
  - Existing branches keep what they sell today: every active service, with the list the branch had.
  - As today ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)), Admin and Mercadotecnia both set which list a branch sells from: Admin in the Sucursales pop-up, Mercadotecnia in Precios (the same services editor). (Changed the same day: [Precios no longer has it](2026-12-17-promise-laundry-menu.md).) The rest of the branch (name, address, emails) stays Admin only.
  - The table shows the services as chips "Tintorería → Lista AA", like the reference.
- **Usuarios:**
  - The page shows **the branches first**, each with its users under it, and a **Buscar** field that finds users by **name, phone or email** across every branch.
  - Users get optional **Teléfono** and **Correo** fields.
  - A user keeps **one branch** for now ("leave it as just one"), and the roles stay as they are (Cajero, Gerente, Administrador, Mercadotecnia): the reference's Admin Tienda, Supervisor, Superusuario and Root are not added.
- **Monedas:**
  - **One list for the whole system**, not per branch ("allow all the system to choose"): MXN is the base (rate 1); the Admin adds currencies (USD, EUR, CAD…) with a **manual exchange rate** in pesos per unit, and switches each one on or off.
  - **Prices stay in pesos.** In **Cobrar**, the cashier can choose the currency the customer pays in, and the screen shows the total converted with the current rate (for example $1,234.56 at 17.92 = US$68.89).
  - The **language** of the POS is not built: every screen is in Spanish (team decision), and translating the app is a separate project.
  - **Recording a payment in another currency** (what the drawer holds, the change, the Corte) depends on the client's answers below. Until then it is ⏸: the converted total is shown for reference and the payment is recorded in pesos.

## Questions for the client (Spanish, ready to send)

> **Pagos en otra moneda (dólares, euros…)**
> 1. Cuando el cliente paga en dólares, ¿el **cambio** se le entrega en pesos o en dólares?
> 2. ¿La caja guarda los dólares aparte? En el **corte de caja**, ¿se cuentan los dólares por separado de los pesos?
> 3. ¿Se aceptan **tarjetas** en dólares, o solo efectivo?
> 4. ¿Quién actualiza el **tipo de cambio** y cada cuándo (diario, semanal)? ¿Debe ser el mismo en todas las sucursales?
> 5. ¿Cómo se **redondea** el total convertido? Por ejemplo, US$68.89 se cobra así, o se redondea a US$69.
> 6. La factura se emite en pesos. ¿Algún cliente necesita la factura en dólares?
