# Client answers · 2026-11-28: advance, accounts receivable, cancellation

A new rule from the client on advances and unpaid balances, their answers to our follow-up questions, and a proposal for cancelling tickets. The client's text is kept as received; each part is followed by our interpretation.

## Original text

**The rule** (the client sent it in English):

> Ideally, I always require payment in advance.
> If a partial payment is made, that's fine—but absolutely nothing gets handed over until the full amount is paid.
> We should record these as accounts receivable, and ensure they are tracked in our reports and cash reconciliations so we know the total value of all such outstanding balances.

**Our questions** (sent in Spanish):

> 1. **Anticipo:** ¿el sistema debe **obligar** a dejar un anticipo, o solo recomendarlo? Si es obligatorio, ¿hay un mínimo (por ejemplo 50%) o basta con cualquier monto mayor a $0?
> 2. **Cuentas por cobrar en el corte:** ¿qué quieres ver en el corte? Propongo: lo que quedó pendiente de los tickets de ese turno, lo que se cobró de tickets anteriores, y el total pendiente de la sucursal.
> 3. **Antigüedad:** ¿a partir de cuántos días un saldo pendiente se considera atrasado? ¿Qué pasa con prendas que nunca recogen?

**Their answers:**

> 1) Solo recomendar
> 2) Lo de ese turno, el total historico de la sucursal
> 3) Si no las recogen y no han pagado hasta que las cancele un supervisor, operaciones o un usuario con los permisos

**Follow-up on cancellation:**

> bueno, si es el supervisor/facilitador si
> en realidad todos los que tengan permiso
> a menos que
>
> haz otro usuario
> con casi todos los superpoderes menos todo lo que tenga que ver con la operación
> a ese usuario lo vamos a llamar administración
> y para cancelar que sea con doble verificación
> operaciones y facilitadores "hacen la solicitud de cancelación" y administración lo verifica y hace la cancelación
> ese es el proceso actual, administración es Isaac, contabilidad
> si no lo aceptan ellos no se cancela ni madres y puede seguir activa
> y administración no puede cancelar por sus huevos nada mas, tiene que hacer esa solicitud previa
> y ya nadie tiene tanto poder
> que te parece?
> y claro, un log de movimientos
> por si un día me vuelvo al lado oscuro y me quiero llevar unas botas

## Interpretation

### 1. The advance is recommended, not required
A ticket can still be created with $0 paid. When the cashier chooses "Sin pago ahora", the wizard reminds them that an advance should be taken, but it does not block them. Any amount up to the total is still allowed, with no minimum.

### 2. Nothing is delivered until the ticket is fully paid
**Delivery is refused while `BalanceDue > 0`.** This includes partial delivery: no garment of a ticket leaves while the ticket owes money. Delivery is part of the garment lifecycle (on hold), so this rule is enforced when that is built. It answers question 6 of the [garment lifecycle questions](2026-11-27-garment-lifecycle-questions.md).

### 3. Unpaid balances are accounts receivable (cuentas por cobrar)
The branch's receivables are the tickets that still owe money and are not cancelled. The total is tracked in two places:
- **A report** listing those tickets, with the branch's total.
- **The shift close (Corte Z)**, which shows:
  - **this shift:** what the tickets created in this shift still owed when it closed
  - **historical:** the branch's total outstanding when the shift closed, counting all its tickets

We also show what this shift **collected from older tickets**, because it is what makes the historical total go down.

### 4. A ticket stays receivable until someone cancels it
There is no overdue limit: an unpaid, uncollected ticket stays receivable **until it is cancelled** by someone allowed to.

### 5. Cancellation with double approval: ⏸ on hold
The client proposes:
- a new role, **Administración** (today Isaac, accounting), with almost every permission except daily operations
- **two people to cancel:**
  1. Operaciones or a facilitador **requests** the cancellation.
  2. Administración **checks and approves** it, and only then is the ticket cancelled.
  3. If Administración rejects it, the ticket stays active.
  4. Administración can't cancel without a prior request.
- a **log of every action**, so that nobody, the owner included, can take anything quietly

This is the standard "four-eyes" control (segregation of duties), and we agree with it. It is a feature of its own and is **on hold** until these questions are answered:

> 1. **Roles:** hoy el sistema tiene Cajero, Gerente, Administrador (crea usuarios y sucursales) y Mercadotecnia. ¿"Supervisor/facilitador" es el Gerente? ¿"Operaciones" es otro rol nuevo? ¿"Administración" (Isaac) es distinto del Administrador del sistema?
> 2. **¿Todas las cancelaciones?** Si un cajero se equivoca al capturar un ticket y lo quiere cancelar 5 minutos después, ¿también necesita aprobación de Administración, o solo las cancelaciones de prendas no recogidas?
> 3. **¿Después de cuántos días** una prenda se considera abandonada y se puede pedir la cancelación?
> 4. **Si el ticket tenía anticipo**, al cancelarlo, ¿se devuelve, se queda como ingreso, o depende?
> 5. **¿Qué pasa con la prenda** cancelada: se dona, se vende, se desecha? ¿Se registra?

**When we build it, close these gaps:**
- **Different people:** the approver must be a different *user* from the requester (checked by user ID, not only by role), and one person can't hold both roles.
- **User creation is the weak spot:** whoever creates users could create a fake requester. Every user change is already audited; the owner should also be alerted.
- **A locked log:** the code only ever inserts into `audit_logs`, but someone with database access could still edit it. A PostgreSQL trigger that rejects `UPDATE` and `DELETE` makes it append-only.
- **Pending requests:** while a request waits, the ticket stays active. If the customer pays and picks up, the request closes.
- **Reasons:** a reason is required to request and to reject.
