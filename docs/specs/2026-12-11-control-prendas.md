# Control prendas and other notes (2026-12-11)

Notes relayed by the developer on 2026-12-11, word for word:

> al momento de asignar la sucursal se le asigna los servicios también van a poder modificar
> las sucursales se les puede asignar servicios
>
> los conjuntos que tenga mas piezas van la cantidad de marcadores esta en config caja
>
> Prendas
> tener una que diga control prendas y otra inventario prendas
> Control de prendas
> al cobrar la prenda moverlo a control de prenda y de ahi cambia el estadus de recepción a lavado
>
> debe a ver un check al moemtno de entregar la prenda hay un check y el botón y cambia el estatus
>
>
> admin
>
> debes poder seleccionar a quien se le aplica y desplegar la lista de prendas y seleccionar con cuales si y cuales no
>
> pipe resumen de entregas también poder buscar por fecha
>
> sello al momento de vender
>
> si escoje tintoreria mostrar los sellos y asignar mostrar si tiene promo para su próxima venta

The developer then shared the reference screens for **Control prendas** and described the flow (same day):

> in the second SS there is a botton when you click it you change the status from recepcion to lavado and show 2 extra button like this in the 3 SS
>
> then in that when you do click the one that have a box it pop this panel. the user most click the checkbox of conrimo que la prenda esta lista para entregar and can cancel or confirmar and the last ss is the end of that flow.

The screens: a search card "Identificador del marcador" ("Escanea o escribe el ID del marcador", **Buscar prenda**), and a table "Prendas en proceso" (n prendas) with Marcador, Ticket, Cliente, Servicio, Prenda, Estatus and Acciones. Per status:
- **Recepción:** a green → button.
- **Lavado:** a green box button and a blue ↻ button.
- **Armado:** a "Lista para entregar" badge and a blue ↻ button.

Follow-up answers from the developer:
- ↻ goes **back one step**.
- The flow is **Recepción → Lavado → Armado**; Armado is the end.
- Who may use ↻ is **on hold**: build the function now, discuss later.

Later the same day, for **Confirmar entrega** in Entregas, with the reference screens (the Entregas table with Recibido and En proceso tickets, and the "Confirmar entrega" dialog: Ticket, Cliente, Prendas, Saldo, "Al confirmar, el ticket quedará como Entregado…", Nombre de quien recibe, the check "El cliente confirma que recibe sus prendas", Cancelar and Confirmar entrega):

> in the same branch can we finish making the entregas also. so when we do the armado in entrega of that we have the estatus of recibido the second SS is fromt recibido to en proceso and the last one is from proceso. i see thats the last proces so just leave it as finish status and i will ask what is next

Follow-up answers from the developer:
- A ticket is delivered **only when all its garments are Armado** (the reference allows Entregar from Recibido; we don't).
- **The ticket's status follows its garments** in Control prendas.
- **Entregado is the final status** for now; the developer will ask the client what comes after.

After seeing it built, the developer on which tickets Entregas lists:

> mmm i need that in entrega just to show the one that we have the status of armado in control prendas. the flow is:
>
> control prenda we do everything until armado then en entregas we just display the one that we did armado in entregas

And on where delivered garments go:

> i see something. so when the status is armado and when we do the entregar. we don't show anymore that in entregas and control prendas. so i think for now create a new status that say entregado and display in inventario prendas. maybe creating another tab there that is prendas entregadas or something like that, what do you think?

Follow-up answers from the developer: a tab in Inventario prendas (recommended), in the same branch.

And on the side menu:

> okay last thing. i think we can put togheter inventario prendas, control prendas and entregas. not in a page i mean in the side bar to put it togheter, idk if i explain my self. like when i click it display the options. you think is a good idea?

Follow-up answers from the developer: the group is called **Prendas** (recommended), built now in the same branch.

## Our interpretation
- **Control prendas** is the garment lifecycle (roadmap step 8), used by the **branch**. Its statuses map to the ones already in the code: Recepción = `Dirty`, Lavado = `Washed`, Armado = `Assembled`. En tránsito and Planchado are not used by this flow.
- Each change moves **one garment** one step and is saved as its own row: the garment, its ticket, who and when, from and to. The ticket and the customer come from the garment's ticket ([2026-11-26 answer 4](2026-11-26-client-answers.md#4-garment-status-history-explanation-pending)).
- Moving to Armado asks for the check "Confirmo que la prenda está lista para entregar".
- **The ticket's status follows its garments:** all in Recepción → Recibido; all Armado → Listo para entregar; any other mix → En proceso.
- **Entregas lists only the tickets that are Listo para entregar** (every garment Armado). A ticket still in Recepción or Lavado is worked in Control prendas and doesn't show in Entregas until it is ready.
- **The side menu groups the three pages under "Prendas"**, which opens to show Control prendas, Entregas and Inventario prendas (the order of the garment's life). It opens by itself on those pages.
- **Delivered garments show in Inventario prendas, tab "Entregadas".** The Entregado status already existed (Confirmar entrega sets it on the ticket and every garment), so no new status is needed. The tab searches by **delivery date** and shows who received and who handed over each one. It also covers most of the "resumen de entregas … buscar por fecha" note (question 9).
- **Confirmar entrega** needs every garment Armado, no balance (as decided on [2026-11-28](2026-11-28-advance-and-receivables.md)), the receiver's name and the customer's check. Then the ticket and all its garments are Entregado, with who received them, who handed them over and when.
- The rest of the notes (services per branch, sets with several labels, the delivery check, the Admin selection, the date search in Entregas and the stamps) are separate features, recorded with their questions below.

## Questions for the client (Spanish, ready to send)

> **Control de prendas**
> 1. "Al cobrar la prenda moverlo a control de prenda": ¿una prenda entra a Control de prendas solo cuando su ticket está **pagado completo**, o desde que se crea el ticket (aunque no tenga pago o solo tenga anticipo)? Por ahora mostramos todas las prendas de la sucursal que no se han entregado.
> 2. ~~¿El estatus del ticket sigue a sus prendas?~~ *Answered by the developer 2026-12-11: yes.*
> 2b. Después de **Entregado**, ¿hay algún otro paso o estatus (por ejemplo, encuesta, garantía o reclamo)?
> 3. El botón ↻ regresa la prenda un paso (Armado → Lavado → Recepción). ¿Quién puede usarlo: cualquier empleado de la sucursal, o solo el gerente?
>
> **Entrega**
> 4. El check al entregar, ¿es para revisar que estén todas las prendas del ticket, o el cliente puede llevarse solo algunas?
>
> **Otros puntos**
> 5. **Conjuntos:** ¿el número de marcadores depende del producto (por ejemplo, Traje 2 piezas = 2 marcadores)? ¿Por qué se configura en Config. Caja y no en el producto?
> 6. **Servicios por sucursal:** ¿quién asigna los servicios a una sucursal, Administración o Mercadotecnia? ¿Se asignan líneas completas (Tintorería, Planchado, 7PLUS) o prendas específicas?
> 7. **"Seleccionar a quién se le aplica":** ¿a qué pantalla de Admin se refiere: servicios por sucursal, promociones u otra? ¿"A quién" son sucursales o clientes?
> 8. **Sellos:** ¿cuántos sellos da una venta (uno por ticket, por prenda o por monto)? ¿Cuántos se necesitan y qué promoción se gana? ¿Solo cuenta Tintorería? ¿Vencen?
> 9. **Resumen de entregas:** además de buscar por fecha, ¿qué datos necesitan ver (tickets entregados por día, por empleado, montos)?
