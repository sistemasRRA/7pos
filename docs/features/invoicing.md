# Invoice requests (facturas)

## What it does
A customer can ask for an **invoice (factura, CFDI)** for their ticket **once it is paid in full**. Nothing opens by itself: a paid ticket shows a **"Solicitar factura"** button, and the cashier taps it when the customer asks:
- right after the sale, on the created ticket in the wizard
- any time later, on the ticket in **Cobrar**

The button opens a **"Solicitud de factura"** dialog where the cashier types the customer's fiscal data.

7Pos **records the request**, and **accounting issues the CFDI** and sends it to the customer's email. 7Pos doesn't stamp invoices (that needs a PAC, an authorized certification provider) and doesn't send emails yet.

Source: the developer's reference screens and decisions (2026-12-04), which follow the customer's current process.

## Rules

**The request** (`InvoiceService.RequestAsync`)
1. One request per ticket. The database enforces it (`ix_invoice_requests_ticket_id`), so two terminals can't both save one.
2. **Only when the ticket is paid in full** (`BalanceDue = 0`). So the SAT *método de pago* is always **PUE** (pago en una sola exhibición), and nothing needs recording.
3. It records who asked and when, and the ticket's guest.
4. Only active branch staff (Cashier, Manager, Admin) of the **ticket's branch**. Marketing can't. Cancelled tickets can't be invoiced.
5. Audited as `INVOICE_REQUESTED` (ticket, folio, RFC, legal name, total).

**Fiscal data** (CFDI 4.0)
6. **RFC:** 3 letters (company) or 4 (person), a valid date YYMMDD, and a 3-character homoclave. `&` and `Ñ` are allowed. Spaces and dashes are removed and letters uppercased. The generic `XAXX010101000` (público en general) is accepted.
7. **Código postal fiscal:** 5 digits.
8. **Razón social:** required, up to 300 characters, with spaces collapsed and uppercased, as on the customer's *constancia de situación fiscal*.
9. **Régimen fiscal:** a code from SAT's c_RegimenFiscal (`CfdiCatalog.TaxRegimes`).
10. **Uso CFDI:** `G03` Gastos en general (the default) or `S01` Sin efectos fiscales. The other SAT uses (investments, personal deductions, payroll) don't fit a laundry.
11. **Email:** exactly one valid address.

**The form**
12. It starts with the **guest's most recent fiscal data**, so a returning customer only checks it. A guest's first time starts with their name (uppercase) and email.
13. While the ticket still owes money, there is no button. The ticket says the invoice can be requested once it is paid in full.

## Edge cases
- **The customer changes their mind:** "Cancelar" only closes the dialog. "Solicitar factura" stays on the paid ticket.
- **Paid in several payments:** the button appears once the last payment brings the balance to $0.
- **Wrong data after saving:** the request can't be edited yet. Accounting corrects it when issuing the CFDI.

## Code
- Model: [`InvoiceRequest`](../../src/SevenPos.Core/Invoicing/InvoiceRequest.cs), [`CfdiCatalog`](../../src/SevenPos.Core/Invoicing/CfdiCatalog.cs)
- Rules: [`InvoiceService`](../../src/SevenPos.Core/Invoicing/InvoiceService.cs)
- Tests: [`InvoiceServiceTests`](../../tests/SevenPos.Core.Tests/InvoiceServiceTests.cs)
- Screens: [`InvoiceRequestForm`](../../src/SevenPos.UI/Invoicing/InvoiceRequestForm.razor), [`InvoiceRequestSummary`](../../src/SevenPos.UI/Invoicing/InvoiceRequestSummary.razor), [`Modal`](../../src/SevenPos.UI/Shared/Modal.razor), used by [`TicketWizard`](../../src/SevenPos.UI/Tickets/TicketWizard.razor) and [`CollectPayment`](../../src/SevenPos.UI/Cash/CollectPayment.razor)

## Not built yet
- **Sending the email** (the reference screen mentions a Google Workspace bridge), and a list of requests for accounting with their status (pending or issued).
- Editing or cancelling a request.
- Checking that the régimen fits the RFC type (company or person). SAT refuses mismatches when stamping.

## Open questions
1. Should 7Pos **send the request by email** to accounting, and to which address? Or will accounting read a list in 7Pos?
2. Does accounting need **other uses CFDI** besides G03 and S01?
3. Should the invoice show the IVA breakdown per ticket (it always does in a CFDI)? This ties to the open IVA question in the roadmap.
