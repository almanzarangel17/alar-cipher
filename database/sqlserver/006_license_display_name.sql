USE PostQuantumLicensing;
GO

IF COL_LENGTH('licensing.Licenses', 'DisplayName') IS NULL
BEGIN
    ALTER TABLE licensing.Licenses ADD DisplayName NVARCHAR(150) NULL;
END
GO
