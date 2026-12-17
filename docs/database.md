# Database diagram

Generated from the real database by `python3 tools/db_diagram.py`. Do not edit by hand.

Reading the lines: `||--o{` = one to many; `|o--o{` = optional (nullable FK).
Types are PostgreSQL types: `numeric` = money (exact decimals), `timestamptz` = UTC date and time.

```mermaid
erDiagram
    attendances {
        uuid id PK
        uuid user_id FK
        uuid branch_id FK
        text type
        timestamptz timestamp_utc
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    audit_logs {
        uuid id PK
        uuid user_id FK "nullable"
        uuid branch_id FK
        text action
        text old_value "nullable"
        text new_value "nullable"
        timestamptz created_at_utc
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    branch_service_lines {
        uuid id PK
        uuid branch_id FK
        uuid service_line_id FK
        uuid price_list_id FK
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    branches {
        uuid id PK
        text name
        text alert_emails "nullable"
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        varchar code UK
        varchar address "nullable"
        varchar email "nullable"
        varchar phone "nullable"
    }
    cash_withdrawals {
        uuid id PK
        uuid shift_id FK
        numeric amount
        text reason
        timestamptz created_at_utc
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        uuid user_id FK
    }
    categories {
        uuid id PK
        text name
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    contract_service_lines {
        uuid id PK
        uuid contract_id FK
        uuid service_line_id FK
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    contracts {
        uuid id PK
        uuid branch_id FK
        varchar title
        varchar body
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    coupons {
        uuid id PK
        varchar code
        uuid promotion_id FK
        date expires_on "nullable"
        int4 max_uses
        bool enabled
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    currencies {
        uuid id PK
        varchar code UK
        varchar name
        varchar symbol
        numeric rate
        timestamptz rate_updated_at_utc
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    deposits {
        uuid id PK
        uuid shift_id FK
        uuid user_id FK
        text kind
        numeric amount
        text observations "nullable"
        timestamptz created_at_utc
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        jsonb bills "nullable"
        jsonb cards "nullable"
    }
    garment_modifiers {
        uuid id PK
        uuid garment_id FK
        uuid modifier_id FK
        numeric charge_applied
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    garment_status_changes {
        uuid id PK
        uuid garment_id FK
        uuid ticket_id FK
        uuid user_id FK
        text from_status
        text to_status
        bool is_step_back
        timestamptz changed_at_utc
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    garments {
        uuid id PK
        text code UK
        uuid ticket_id FK
        uuid product_id FK
        numeric price_charged
        text status
        text damage_evidence_json "nullable"
        text photo_url "nullable"
        text location "nullable"
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        numeric list_price
        int4 charged_kilos "nullable"
        numeric weight_kg "nullable"
    }
    guest_addresses {
        uuid id PK
        uuid guest_id FK
        text street "nullable"
        text neighborhood "nullable"
        text postal_code
        numeric latitude "nullable"
        numeric longitude "nullable"
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    guests {
        uuid id PK
        text phone UK
        text full_name
        text email "nullable"
        date birth_date "nullable"
        timestamptz last_visit_utc "nullable"
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        timestamptz created_at_utc
        bool marketing_consent
        timestamptz marketing_consent_at_utc "nullable"
    }
    invoice_requests {
        uuid id PK
        uuid ticket_id FK, UK
        uuid guest_id FK
        uuid requested_by_user_id FK
        timestamptz requested_at_utc
        varchar rfc
        varchar postal_code
        varchar legal_name
        varchar tax_regime
        varchar cfdi_use
        varchar email
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    modifier_groups {
        uuid id PK
        text name
        int4 sort_order
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    modifier_service_lines {
        uuid id PK
        uuid modifier_id FK
        uuid service_line_id FK
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    modifiers {
        uuid id PK
        text name
        text charge_type
        numeric charge_value
        int4 sort_order
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        uuid modifier_group_id FK
    }
    payments {
        uuid id PK
        uuid ticket_id FK
        uuid shift_id FK
        numeric amount
        text type
        text method
        timestamptz paid_at_utc
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        uuid user_id FK
        text card_brand "nullable"
        text card_type "nullable"
        numeric cash_received "nullable"
        jsonb received_bills "nullable"
    }
    price_list_items {
        uuid id PK
        uuid price_list_id FK
        uuid product_id FK
        numeric price
        timestamptz effective_from_utc
        uuid set_by_user_id FK
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    price_lists {
        uuid id PK
        text name UK
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        text tier
    }
    product_modifiers {
        uuid id PK
        uuid product_id FK
        uuid modifier_id FK
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    products {
        uuid id PK
        uuid category_id FK
        text name
        numeric base_price
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        uuid service_line_id FK
        int4 min_kilos "nullable"
    }
    promotion_targets {
        uuid id PK
        uuid promotion_id FK
        uuid service_line_id FK "nullable"
        uuid product_id FK "nullable"
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    promotions {
        uuid id PK
        text name
        text type
        text scope
        numeric percent "nullable"
        int4 min_garments "nullable"
        numeric fixed_price "nullable"
        date starts_on
        date ends_on
        int4 days
        uuid branch_id FK "nullable"
        bool enabled
        bool combinable
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    service_lines {
        uuid id PK
        text name
        int4 sort_order
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        int4 max_promise_days
    }
    shifts {
        uuid id PK
        uuid branch_id FK
        uuid user_id FK
        numeric opening_cash
        timestamptz opened_at_utc
        timestamptz closed_at_utc "nullable"
        numeric counted_cash "nullable"
        numeric cash_difference "nullable"
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        uuid closed_by_user_id FK "nullable"
        jsonb card_count "nullable"
        timestamptz card_counted_at_utc "nullable"
        numeric card_difference "nullable"
        jsonb cash_count "nullable"
        timestamptz cash_counted_at_utc "nullable"
        numeric counted_card "nullable"
    }
    ticket_discounts {
        uuid id PK
        uuid ticket_id FK
        uuid promotion_id FK
        uuid coupon_id FK "nullable"
        text description
        numeric amount
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    ticket_settings {
        uuid id PK
        uuid branch_id FK, UK
        varchar business_name
        varchar rfc "nullable"
        varchar footer "nullable"
        bytea logo "nullable"
        varchar logo_content_type "nullable"
        text ticket_printer
        varchar ticket_printer_name "nullable"
        text label_printer
        varchar label_printer_name "nullable"
        bool print_garment_labels
        timestamptz last_modified_utc
        text sync_status
        bool is_active
    }
    tickets {
        uuid id PK
        int4 folio
        text public_order_id UK
        uuid branch_id FK
        uuid guest_id FK
        uuid cashier_id FK
        uuid shift_id FK "nullable"
        timestamptz created_at_utc
        numeric subtotal
        numeric discounts
        numeric total
        numeric balance_due
        text status
        text origin
        text signature_url "nullable"
        text cancellation_reason "nullable"
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        timestamptz delivered_at_utc "nullable"
        uuid delivered_by_user_id FK "nullable"
        varchar received_by "nullable"
        timestamptz promised_at_utc "nullable"
    }
    users {
        uuid id PK
        text name
        text pin_hash
        text role
        uuid branch_id FK
        timestamptz last_modified_utc
        text sync_status
        bool is_active
        int4 failed_pin_attempts
        timestamptz locked_until_utc "nullable"
        varchar email "nullable"
        varchar phone "nullable"
    }

    branches ||--o{ attendances : "branch_id"
    branches ||--o{ audit_logs : "branch_id"
    branches ||--o{ branch_service_lines : "branch_id"
    branches ||--o{ contracts : "branch_id"
    branches |o--o{ promotions : "branch_id"
    branches ||--o{ shifts : "branch_id"
    branches ||--o{ ticket_settings : "branch_id"
    branches ||--o{ tickets : "branch_id"
    branches ||--o{ users : "branch_id"
    categories ||--o{ products : "category_id"
    contracts ||--o{ contract_service_lines : "contract_id"
    coupons |o--o{ ticket_discounts : "coupon_id"
    garments ||--o{ garment_modifiers : "garment_id"
    garments ||--o{ garment_status_changes : "garment_id"
    guests ||--o{ guest_addresses : "guest_id"
    guests ||--o{ invoice_requests : "guest_id"
    guests ||--o{ tickets : "guest_id"
    modifier_groups ||--o{ modifiers : "modifier_group_id"
    modifiers ||--o{ garment_modifiers : "modifier_id"
    modifiers ||--o{ modifier_service_lines : "modifier_id"
    modifiers ||--o{ product_modifiers : "modifier_id"
    price_lists ||--o{ branch_service_lines : "price_list_id"
    price_lists ||--o{ price_list_items : "price_list_id"
    products ||--o{ garments : "product_id"
    products ||--o{ price_list_items : "product_id"
    products ||--o{ product_modifiers : "product_id"
    products |o--o{ promotion_targets : "product_id"
    promotions ||--o{ coupons : "promotion_id"
    promotions ||--o{ promotion_targets : "promotion_id"
    promotions ||--o{ ticket_discounts : "promotion_id"
    service_lines ||--o{ branch_service_lines : "service_line_id"
    service_lines ||--o{ contract_service_lines : "service_line_id"
    service_lines ||--o{ modifier_service_lines : "service_line_id"
    service_lines ||--o{ products : "service_line_id"
    service_lines |o--o{ promotion_targets : "service_line_id"
    shifts ||--o{ cash_withdrawals : "shift_id"
    shifts ||--o{ deposits : "shift_id"
    shifts ||--o{ payments : "shift_id"
    shifts |o--o{ tickets : "shift_id"
    tickets ||--o{ garment_status_changes : "ticket_id"
    tickets ||--o{ garments : "ticket_id"
    tickets ||--o{ invoice_requests : "ticket_id"
    tickets ||--o{ payments : "ticket_id"
    tickets ||--o{ ticket_discounts : "ticket_id"
    users ||--o{ attendances : "user_id"
    users |o--o{ audit_logs : "user_id"
    users ||--o{ cash_withdrawals : "user_id"
    users ||--o{ deposits : "user_id"
    users ||--o{ garment_status_changes : "user_id"
    users ||--o{ invoice_requests : "requested_by_user_id"
    users ||--o{ payments : "user_id"
    users ||--o{ price_list_items : "set_by_user_id"
    users |o--o{ shifts : "closed_by_user_id"
    users ||--o{ shifts : "user_id"
    users ||--o{ tickets : "cashier_id"
    users |o--o{ tickets : "delivered_by_user_id"
```
