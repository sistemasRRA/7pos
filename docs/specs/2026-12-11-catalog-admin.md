# Catalog admin: Servicios, Productos, Modificadores and Texturas (2026-12-11)

## Source
The developer, with four reference screens of an Admin section (side menu: Catálogo › Servicios, Productos, Modificadores, Texturas, Listas de Precios; Comercial › Promociones, Cupones; Operación › Sucursales, Usuarios, POS idioma/moneda):
- **Servicios:** cards Total servicios (7) and Productos (164); a table ID (tintoreria, 7shoes, 7plus, lavanderia_granel, planchado, sastreria, SVC-001), Servicio, Productos, Acciones (edit, delete); a "Nuevo" button.
- **Productos:** a search box, a service filter, a group filter, "164 de 164"; a table ID (TINT_001…), Nombre, Servicio, Grupo (ESPECIAL, HOGAR, BLANCOS, PRENDAS, ACCESORIOS), Precio base, Acciones; "Nuevo".
- **Modificadores:** a table ID (MOD_LINO…), Nombre, Categoría (Textil, Almidón, Urgente, Suciedad, Espesor, Extra), Tipo (Porcentaje), Valor (+15%), Aplica a (tintoreria,planchado…), Acciones; "Nuevo".
- **Texturas:** cards Total texturas (14) and Aplicación (Todos los servicios); a table ID (TEX-001…), Textura (Liso, Cuadros, Rayas, Puntos, Estampado, Tejido, Gamuza, Piel, Mezclilla, Pana, Encaje, Bordado…), Descripción, Acciones; "Nueva Textura".

> les go to the admin
>
> so in the part of servicios we just create like catalogo for example as it show tintoreria/7shoes etc for that we can move to product
>
> in that seccion we can create product that we can sell for example mantel and we can select in which servicio can go it is going to be able to edit it like making a pop. also able to filter or a seach so we can find the product.
>
> Modificadores. they are the extras price of depends of the user what they required, for example for each product we can put modificadores but not all modificadores can go in all the products
>
> texturas is just something visual like a caracteristic.

Follow-up answers from the developer:
- **Who edits:** Mercadotecnia **and Admin** (ADR 0011 said Mercadotecnia only).
- **Modifiers:** **shared, like the reference**: one "Lino +15%" with the services it applies to, instead of one copy per service.
- **Texturas:** picked **per garment in Nueva venta**; optional, never changes the price.
- **Layout:** an **Admin sub-menu in the side menu** (like the Prendas group), not tabs.

Later, on the branch plan (Modificadores first planned as a second branch):

> the modificadores are in the same branch, because we need to asign them to the productos

## Our interpretation
- **Servicios** are our service lines (`ServiceLine`). **Productos** are `Product`, and the reference's **Grupo** is our `Category` (Prendas, Hogar, Blancos…). **Precio base** is the list A price; AA, B and C follow it ([ADR 0016](../decisions/0016-price-lists-follow-list-a.md)).
- **Modificadores** are our `Modifier` options, their **Categoría** is our modifier group (Textil, Almidón…), and which ones each product offers is already `ProductModifier`. Today every option has the same value in every service, so sharing them merges copies without changing any price. The groups' step order differs by service (Almidón is step 3 in Planchado, 6 in Tintorería).
- **Texturas** are new: a list of characteristics (Liso, Cuadros…), chosen optionally for a garment to help recognize it.
- Nothing is deleted: "delete" deactivates, so old tickets keep their products and extras.
- **Admin can also set prices** (the product pop-up has the price), on every price screen. Recorded in [ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md).
- It is built in two branches, each merged before the next:
  1. `feature/catalog-admin`: the Admin sub-menu, Servicios, Productos, and shared **Modificadores** with choosing a product's modifiers in its pop-up.
  2. `feature/textures`: Texturas, picked in Nueva venta.
- **Step order:** one shared order is enough today. Planchado (Tamaño, Textil, Almidón, Urgente) and 7PLUS (Tamaño, Suciedad, Extra, Urgente) ask their categories in the same relative order as Tintorería's 8 steps, so the wizard asks the same questions in the same order. Only 7shoes, not imported yet, would differ (Suciedad before Textil): question 2. Recorded in [ADR 0018](../decisions/0018-shared-modifiers.md).
- The **ID** columns of the reference (tintoreria, TINT_001, MOD_LINO, TEX-001) are not built: our records have no codes yet (question 3).
- Comercial (Promociones, Cupones) is phase 1b; "POS idioma/moneda" is not planned.

## Questions for the client (Spanish, ready to send)

> **Catálogo**
> 1. Antes acordamos que solo **Mercadotecnia** crea productos y cambia precios. Ahora el **Administrador** también podrá hacerlo (servicios, productos, modificadores, texturas y precios). ¿Están de acuerdo? Todo cambio queda en la bitácora con el usuario.
> 2. Ahora los modificadores se comparten entre servicios, con **un solo orden de pasos**: Tamaño, Textil, Suciedad, Relleno, Espesor, Almidón, Extra, Urgente. Tintorería, Planchado y 7PLUS preguntan en ese mismo orden. En la lista de **7shoes**, en cambio, Suciedad va antes que Textil. ¿Podemos usar el orden de Tintorería para todos los servicios?
> 3. En las pantallas de referencia cada registro tiene un **ID** (tintoreria, TINT_001, MOD_LINO, TEX-001). ¿Ese ID lo usan en otro sistema o reporte, o basta con el nombre?
> 4. **Texturas:** ¿se elige una sola textura por prenda o pueden ser varias (por ejemplo, Rayas y Bordado)? ¿Debe aparecer en el ticket impreso?
