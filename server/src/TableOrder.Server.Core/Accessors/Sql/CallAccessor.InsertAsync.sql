INSERT INTO Calls (
    TenantId,
    Id,
    StoreId,
    VisitId,
    ReasonCode,
    Status,
    DeviceId,
    CreatedAt,
    AcknowledgedAt,
    DoneAt
) VALUES (
    /*@ tenantId */'',
    /*@ id */'',
    /*@ storeId */'',
    /*@ visitId */'',
    /*@ reasonCode */'',
    'Open',
    /*@ deviceId */NULL,
    /*@ now */'',
    NULL,
    NULL
)
