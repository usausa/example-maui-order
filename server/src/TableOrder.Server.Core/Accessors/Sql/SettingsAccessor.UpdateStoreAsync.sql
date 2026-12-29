UPDATE
    Stores
SET
    Languages = /*@ languages */'',
    PaymentMethods = /*@ paymentMethods */'',
    ElectronicReceipt = /*@ electronicReceipt */1,
    IssuerName = /*@ issuerName */NULL,
    InvoiceRegistrationNumber = /*@ invoiceRegistrationNumber */NULL,
    Features = /*@ features */'',
/*% if (IsNotNull(staffPinHash)) { */
    StaffPinHash = /*@ staffPinHash */'',
/*% } */
    SettingsVersion = SettingsVersion + 1,
    UpdatedAt = /*@ now */'',
    Version = Version + 1
WHERE
    TenantId = /*@ tenantId */''
    AND Id = /*@ storeId */''
    AND Version = /*@ version */0
