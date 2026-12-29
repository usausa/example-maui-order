INSERT INTO Devices (
    TenantId,
    Id,
    StoreId,
    Kind,
    Name,
    TableId,
    PublicKey,
    IsActive,
    RegisteredAt,
    RevokedAt,
    CreatedAt,
    UpdatedAt,
    Version
) VALUES (
    /*@ tenantId */'',
    /*@ id */'',
    /*@ storeId */'',
    /*@ kind */'Table',
    /*@ name */'',
    /*@ tableId */NULL,
    /*@ publicKey */'',
    1,
    /*@ now */'',
    NULL,
    /*@ now */'',
    /*@ now */'',
    1
)
