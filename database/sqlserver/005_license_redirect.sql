USE PostQuantumLicensing;
GO

IF COL_LENGTH('licensing.Licenses', 'RedirectTemplate') IS NULL
BEGIN
    ALTER TABLE licensing.Licenses ADD RedirectTemplate NVARCHAR(1000) NULL;
    EXEC(N'UPDATE l SET RedirectTemplate = p.AccessUrlTemplate
        FROM licensing.Licenses l
        JOIN licensing.LicensePlans lp ON lp.LicensePlanId = l.LicensePlanId
        JOIN licensing.Products p ON p.ProductId = lp.ProductId;');
END
GO
