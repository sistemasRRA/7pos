# Config. Caja

## What it does
**Configuración › Config. Caja** (`/settings/cash-register`) sets up what each branch's printed ticket says and which printers print it. The developer asked for it on 2026-12-17 ([spec](../specs/2026-12-17-config-caja.md)). It is built in three parts, each in its own branch:

1. ✅ **Configuración Ticket** (this part): the logo, Datos del negocio, Impresoras (saved only), Contratos with their services, the switch Imprimir marcadores por prenda, and a preview of the ticket and a marker.
2. **Printing:** Conectar QZ, Probar ticket and Probar marcador, and printing the ticket and markers from Nueva venta and Consulta de tickets. It needs QZ Tray installed on each branch's computer.
3. **Notificaciones Caja:** the email queue and the email reports. It needs the client's Google Workspace credentials.

Only an **Admin** sees it, for now. The Admin picks the branch at the top right, which starts on their own branch. Everything on the page belongs to that branch.

## Rules

**Who** (`TicketSettingsService`)
1. Only an **active Admin** reads or changes Config. Caja, for **any branch**. The menu heading **Configuración** and the item **Config. Caja** appear only for an Admin. Anyone else gets nothing, and every change they try is refused.

**Defaults**
2. A branch that was never configured shows these defaults:
   - Nombre "7Clean"
   - Pie de ticket "Gracias por su preferencia"
   - no RFC and no logo
   - the EPSON TM-T20 and Xprinter XP-T453B profiles, with no printer names
   - markers off and no contracts

   The branch's settings row is created the first time something is saved.

**Datos del negocio**
3. **Nombre**, **RFC** and **Pie de ticket** are stored **per branch**.
   - **Nombre**: 2 to 60 characters.
   - **RFC**: optional; when given it must be a valid RFC. It is stored upper case, without spaces or dashes, with the same rule as the invoices.
   - **Pie de ticket**: optional, up to 120 characters.

   **Dirección** and **Teléfono** are the **branch's own**: saving here changes them in Sucursales too, with the same rules (address up to 200 characters, phone of 10 digits, stored as the digits alone and shown as 81 1234 5678; the field takes no more than 10). Everything is trimmed, and an empty optional field is stored as nothing.

**Logo**
4. A **PNG or JPEG** of at most **256 KB**. The type is read from the file's content, not its name, so an SVG or a renamed file is refused. Uploading replaces the logo; **Quitar logo** removes it. On the ticket it prints in black and white.

**Impresoras**
5. For each printer, a **profile** and the **name** the printer has on the branch's computer (up to 100 characters, optional).
   - The ticket profile is the only model in the reference, EPSON TM-T20 / ticket 80 mm (ESC/POS, 42 columns).
   - The marker profile is likewise the reference's only model, Xprinter XP-T453B (TSPL, 100 × 25 mm).

   These are saved now and used by part 2.

**Marcadores**
6. **Imprimir marcadores por prenda** is on or off per branch. It saves as soon as it is switched. When printing arrives (part 2), each garment gets one marker with the customer, folio and service.

**Contratos**
7. A branch has its own contracts, each with:
   - a **title** of 3 to 80 characters, unique among the branch's contracts (case is ignored);
   - a **text** of up to 4,000 characters, with its line breaks kept;
   - its **Servicios aplicables**.

   **A service belongs to at most one contract in a branch**, so each ticket knows which text to print. On screen, a service already in another contract is shown greyed out. Another branch may use the same title and services. A contract may have no services yet; it then prints on no ticket.
8. Only active services can be chosen. Deleting a contract deactivates it: it no longer shows or prints, and its title and services are free again.

**Audit**
9. Each change is recorded with the Admin and the branch:
   - `TICKET_BUSINESS_UPDATED`, with the old and new details
   - `TICKET_LOGO_CHANGED`, with the type and size
   - `TICKET_LOGO_REMOVED`
   - `TICKET_PRINTERS_UPDATED`
   - `TICKET_LABELS_UPDATED`
   - `CONTRACT_CREATED`, `CONTRACT_UPDATED` (old and new) and `CONTRACT_DELETED`

   Saving without changes records nothing.

## The screen
- **Each section saves on its own.** Its button is grey and disabled until something in that section changes, then turns blue. So the page shows one main button at a time ([design](../design.md)). The result shows under the section, in green or red.
- The **preview** on the right follows what is typed, before saving. It shows example data (Juan Pérez, two garments) for the service of the first contract. On screens narrower than 1100 px it moves under the form.
- **Nuevo contrato** adds an empty card at the top. Only one unsaved card can exist at a time.

## Edge cases
- **Changing the branch with unsaved edits** discards them: the page loads the other branch's settings.
- **Two Admins edit the same contract at once:** the last save wins. If both put the same service in two contracts at the same instant, both could pass the check. This is unlikely with one Admin per branch, and part 2 prints every matching contract anyway.

## Code
- Rules: [`TicketSettingsService`](../../src/SevenPos.Core/Settings/TicketSettingsService.cs), [`TicketSettings`](../../src/SevenPos.Core/Settings/TicketSettings.cs), [`Contract`](../../src/SevenPos.Core/Settings/Contract.cs)
- Tests: [`TicketSettingsServiceTests`](../../tests/SevenPos.Core.Tests/TicketSettingsServiceTests.cs)
- Screens: [`CashRegisterConfig.razor`](../../src/SevenPos.UI/Settings/CashRegisterConfig.razor) (`/settings/cash-register`), [`TicketPreview.razor`](../../src/SevenPos.UI/Settings/TicketPreview.razor), [`SectionMessage.razor`](../../src/SevenPos.UI/Settings/SectionMessage.razor)

## Not built yet
- Parts 2 (printing) and 3 (Notificaciones Caja), above.
- The contract's key from the reference ("pieles", "lavanderia"): the title identifies the contract.
- Markers per conjunto (a Traje 2 piezas printing 2 markers): an open client question.
- Branch staff changing anything (for example the printer's name): only the Admin for now.
