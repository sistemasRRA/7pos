# Glossary

The client documents are in Spanish; the code is in English. Use this table to translate. In the database, names are the snake_case form of the code name (`GuestAddress` → table `guest_addresses`). **When you introduce a new concept, add it here in the same commit.**

## Entities

| Client term (Spanish) | Code | Notes |
|---|---|---|
| Invitado | `Guest` | The customer. Identified by WhatsApp phone (10 digits, see `PhoneNumber`), but the key is a UUID. Consentimiento_Marketing → `MarketingConsent`. |
| Direcciones_Invitado | `GuestAddress` | Colonia → `Neighborhood`. |
| Sucursal | `Branch` | A store, owned or franchised. `Code`: short code printed on garment labels. |
| Usuario | `User` | Staff member. Logs in with a PIN. Roles: Cajero `Cashier`, Gerente `Manager`, Administrador `Admin`, Mercadotecnia `Marketing`. |
| Familia | `Category` | Group of products (Camisas, Blancos, Tenis). |
| Producto | `Product` | A garment type with a base price. |
| Modificador | `Modifier` | One option of a group (Tamaño → Mediano). `ChargeType`: `Fixed` ($) or `Percentage` (% of the list price, ADR 0012). |
| Producto_Modificador_Rel | `ProductModifier` | Which modifier options a product offers. |
| Proceso / línea de servicio | `ServiceLine` | Tintorería, Planchado, Sastrería, 7shoes, 7PLUS, Lavandería. Each product belongs to one. |
| Grupo / Categoría (Tamaño, Textil, Almidón…) | `ModifierGroup` | A question of the wizard, shared by every service (ADR 0018). `SortOrder` = the step number (1–8) on the lists. One option per group. Admin › Modificadores calls it Categoría. |
| Aplica a | `ModifierServiceLine` | A service a modifier option applies to. Only that service's products may offer it. |
| Tickets_Cabecera | `Ticket` | An order. Folio_Interno → `Folio`; Order_ID_Publico → `PublicOrderId`; Saldo_Pendiente → `BalanceDue`. |
| Ticket_Items_Pulverizado | `Garment` | One row per physical garment. Item_Pulverizado_ID → `Code` (`BRANCH-YYYYMMDD-FOLIO-SEQ`); Precio_Lista → `ListPrice`; Precio_Cobrado → `PriceCharged`; Ubicacion_Fisica → `Location`. |
| Ticket_Items_Modificadores | `GarmentModifier` | Extras sold on that exact garment. Cargo_Aplicado → `ChargeApplied`. |
| Promoción | `Promotion` | A discount set up by Admin or Mercadotecnia. Tipo → `Type` (2×1 `BuyTwoPayOne`, % Descuento general `PercentOff`, Volumen → % `VolumePercentOff`, Volumen → Precio fijo `VolumeFixedPrice`, Cupón `Coupon`); Aplica a → `Scope` (`Ticket`, `Services`, `Products`, with `PromotionTarget` rows); Días válidos → `Days`; Activa → `Enabled`; Combinable → `Combinable`. |
| Cupón / Código | `Coupon` | A code the cashier types, linked to a Cupón-type promotion. Caducidad → `ExpiresOn`; Usos máximos → `MaxUses` (0 = unlimited); Activo → `Enabled`. |
| Descuento del ticket | `TicketDiscount` | One row per promotion a ticket got, with its coupon and amount. `Ticket.Discounts` is their sum; Usos, and whether a customer already used a promotion, are counted from these rows. |
| Transacciones_Pagos | `Payment` | Naturaleza → `Type`; Metodo_Pago → `Method`. |
| Cajas_Turnos | `Shift` | A cashier shift. Fondo_Inicial → `OpeningCash`. |
| Declaración ciega | (not used) | A count made without seeing the expected amount. 7Pos shows the expected amounts instead ([ADR 0015](decisions/0015-caja-shows-expected-amounts.md)). |
| Faltante / Sobrante | `CashDifference` | Negative = short, positive = over. |
| Salidas de efectivo | `CashWithdrawal` | Cash taken out of the drawer (supplier, expenses, pickups). |
| Asistencias_RRHH | `Attendance` | Time clock entries. |
| Audit_Log / Bitácora | `AuditLog` | |

## Enum values

| Client term | Code |
|---|---|
| Recibido / En Proceso / Listo / En Ruta / Entregado | `TicketStatus.Received / InProcess / Ready / OutForDelivery / Delivered` |
| Sucio / Lavado / Planchado / Armado / Entregado | `GarmentStatus.Dirty / Washed / Ironed / Assembled / Delivered` (plus `InTransit`) |
| Cobro anticipado (anticipo) / Liquidación | `PaymentType.Advance / Settlement`: paid when the ticket is created / paid later, usually at pickup |
| Efectivo / Tarjeta / Wallet / Liga de pago | `PaymentMethod.Cash / Card / Wallet / PaymentLink` (only cash and card accepted today) |
| Mostrador / App Logística / 7Wash / 7clean dark | `TicketOrigin.Counter / CleanCom / SevenWash / SevenCleanDark` |
| Entrada / Inicio comida / Fin comida / Salida | `AttendanceType.ClockIn / LunchStart / LunchEnd / ClockOut` |

## Business vocabulary

| Client term | Meaning | Code (when it exists) |
|---|---|---|
| Corte X | Mid-shift report that does not close the drawer. Its screen was removed on 2026-12-17; the rules stay ([shift closures](features/shift-closures.md)) | `ShiftReportService.GetCorteXAsync` |
| Corte Z | Closing a shift with the saved counts: expected vs counted cash and card. Also used at a shift change | `ShiftService.CloseAsync`, `ShiftReportService.GetReportAsync` |
| Conteo físico | The cash counted by bill and coin, saved on the shift and used at the close | `Shift.CashCount`, `Shift.CountedCash` |
| Conteo de terminal / cierre de lote | The card terminal's totals by type and brand | `Shift.CardCount`, `Shift.CountedCard` |
| Depósito | Cash taken to the bank, or a card batch settled by the terminal | `Deposit`, `ShiftService.DepositAsync` |
| Recibido / Cambio | What the customer hands over in cash, and the change given back | `Payment.CashReceived`, `Payment.Change` |
| Efectivo esperado | Opening cash + cash payments − withdrawals | `ShiftSummary.ExpectedCash` |
| Sobrante / Faltante | Counted cash above / below the expected cash | `Shift.CashDifference` (+ / −) |
| Pulverizar | Splitting a ticket into one row per garment | `Garment` |
| Canon | Subscription tier of a branch; decides which modules and products it gets | `SubscriptionTier` (planned) |
| Matriz de precios | Price list for a zone of branches | `PriceList`; each dated price is a `PriceListItem` |
| MKT / Mercadotecnia | Marketing: the only role that manages items and prices | `UserRole.Marketing` |
| Cobro incremental / modelo Starbucks | Base price + upsell modifiers, asked one by one | `PriceCalculator` |
| Smart Loyalty | Points program | planned (Phase 1c) |
| BOH (back-of-house) | Production area: washing, ironing, assembly | |
| CxC / Cuentas por cobrar | Tickets that still owe money (not cancelled). Shown in Por cobrar and in the Corte Z | `ReceivablesService`, `ShiftSummary.Receivables` |
| Rezagos | Ready garments that were not picked up | |
| Administración | Planned role (accounting) that approves ticket cancellations; on hold | |
| Franquiciatario | Franchise owner | |
| PROFECO | Mexican consumer protection agency; published promotion text is binding | |
| LFPDPPP | Mexican personal data protection law; requires consent for marketing | |
| Naturaleza (Anticipo / Liquidación) | Whether a payment is an advance or settles the balance; the cashier chooses it | `Payment.Type` (`PaymentType.Advance / Settlement`) |
| Link (de pago) | A payment link the customer pays online; recorded once paid | `PaymentMethod.PaymentLink` |
| Tipo / Marca de tarjeta | Crédito or Débito; Visa, Mastercard or American Express | `Payment.CardType`, `Payment.CardBrand` |
| CFDI / Factura | Mexican electronic invoice. 7Pos records the request; accounting issues it | `InvoiceRequest`, `InvoiceService` |
| RFC | Mexican tax ID: 12 characters (company) or 13 (person) | `InvoiceRequest.Rfc` |
| Razón social | Legal name, as on the *constancia de situación fiscal* | `InvoiceRequest.LegalName` |
| Régimen fiscal | The customer's SAT tax regime (c_RegimenFiscal), e.g. 612 | `InvoiceRequest.TaxRegime`, `CfdiCatalog.TaxRegimes` |
| Uso CFDI | What the customer uses the invoice for (c_UsoCFDI), e.g. G03 Gastos en general | `InvoiceRequest.CfdiUse`, `CfdiCatalog.CfdiUses` |
| PUE | SAT método de pago "pago en una sola exhibición". Every 7Pos invoice is PUE, because it is requested only when the ticket is paid in full | |
| Desglose de IVA | Showing the IVA contained in a price that already includes it (never adding it) | [ADR 0010](decisions/0010-prices-include-iva.md) |
| Marcador | The garment's label ID, printed and scanned | `Garment.Code` |
| Config. Caja | Per-branch settings of the printed ticket, printers and contracts | `TicketSettings`, page `CashRegisterConfig` |
| Contrato | Text printed on tickets of its services | `Contract` |
| Pie de ticket | The ticket's last line | `TicketSettings.Footer` |
| Folio | Internal sequential ticket number per branch | `Ticket.Folio` |
| Número de orden | The code the customer receives (8 characters, no look-alikes) | `Ticket.PublicOrderId` |
| Captura / wizard de captura | Creating a ticket at the counter, step by step | `TicketService`, `/tickets/new` |
| Urgente / Exprés | Express service, +50% of the list price | a `Modifier` |
| Lista A / AA / B / C | The price tier of the area where the branch is located. A is the normal price; AA +$10, B −$10, C −$20 ([ADR 0016](decisions/0016-price-lists-follow-list-a.md)) | `PriceList.Tier` (`PriceTier`), chosen per branch and service with `BranchServiceLine` (Operación › Sucursales; [ADR 0020](decisions/0020-price-list-per-branch-service.md)) |
| Precio sugerido | The list price in Marketing's lists | `PriceListItem.Price` |
| Política de calidad | $0 items (paid with a service, repeated cleaning); use still to be explained | |
| Facilitador | The cashier's supervisor; receives reports of missing items | |
| Depósito | Cash the branch deposits the day after the shift close | `Shift` (planned) |
| Promesa de entrega | The day and time by which the ticket is promised to be handed to the customer | `Ticket.PromisedAtUtc`, `DeliveryPromise` |
| Entrega máxima | The latest a service can be promised, in days | `ServiceLine.MaxPromiseDays` |
