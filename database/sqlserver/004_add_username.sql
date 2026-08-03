USE PostQuantumLicensing;
GO

SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH(N'auth.Users', N'UserName') IS NULL
BEGIN
    ALTER TABLE auth.Users ADD UserName NVARCHAR(80) NULL;
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Users_UserName' AND object_id = OBJECT_ID(N'auth.Users'))
BEGIN
    CREATE UNIQUE INDEX UX_Users_UserName ON auth.Users(UserName) WHERE UserName IS NOT NULL;
END;
GO

