UPDATE
    Payments
SET
    Status = 'Completed',
/*% if (IsNotNull(provider)) { */
    Provider = /*@ provider */'',
/*% } */
/*% if (IsNotNull(providerReference)) { */
    ProviderReference = /*@ providerReference */'',
/*% } */
    CompletedAt = /*@ now */'',
    UpdatedAt = /*@ now */''
WHERE
    TenantId = /*@ tenantId */''
    AND Id = /*@ id */''
    AND Status = 'Pending'
