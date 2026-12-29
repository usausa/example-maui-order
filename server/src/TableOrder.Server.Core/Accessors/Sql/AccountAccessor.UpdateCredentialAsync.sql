UPDATE
    AdminUsers
SET
    PasswordHash = /*@ PasswordHash */'',
    MustChangePassword = /*@ MustChangePassword */1,
    SecurityStamp = /*@ SecurityStamp */'',
    TwoFactorEnabled = /*@ TwoFactorEnabled */1,
    AuthenticatorKey = /*@ AuthenticatorKey */NULL,
    RecoveryCodes = /*@ RecoveryCodes */NULL,
    UpdatedAt = /*@ now */'',
    Version = Version + 1
WHERE
    Id = /*@ Id */''
    AND IsActive = 1
    AND Version = /*@ Version */0
