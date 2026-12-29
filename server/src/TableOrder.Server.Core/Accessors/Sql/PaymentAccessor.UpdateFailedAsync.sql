UPDATE
    Payments
SET
    Status = 'Failed',
/*% if (IsNotNull(provider)) { */
    Provider = /*@ provider */'',
/*% } */
/*% if (IsNotNull(providerReference)) { */
    ProviderReference = /*@ providerReference */'',
/*% } */
    FailureReason = /*@ reason */NULL,
    UpdatedAt = /*@ now */''
WHERE
    TenantId = /*@ tenantId */''
    AND Id = /*@ id */''
    AND Status = 'Pending'
