USE PostQuantumLicensing;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM auth.Roles WHERE Code = 'administrator')
    INSERT INTO auth.Roles (Code, Name, Description)
    VALUES ('administrator', N'Administrador', N'Gestiona usuarios, licencias, claves y revocaciones.');

IF NOT EXISTS (SELECT 1 FROM auth.Roles WHERE Code = 'license_manager')
    INSERT INTO auth.Roles (Code, Name, Description)
    VALUES ('license_manager', N'Gestor de licencias', N'Genera, asigna, suspende y revoca licencias.');

IF NOT EXISTS (SELECT 1 FROM auth.Roles WHERE Code = 'auditor')
    INSERT INTO auth.Roles (Code, Name, Description)
    VALUES ('auditor', N'Auditor', N'Consulta validaciones y trazabilidad sin modificar datos.');

IF NOT EXISTS (SELECT 1 FROM auth.Roles WHERE Code = 'customer')
    INSERT INTO auth.Roles (Code, Name, Description)
    VALUES ('customer', N'Cliente', N'Consulta y utiliza las licencias que tiene asignadas.');

IF NOT EXISTS (SELECT 1 FROM licensing.SignatureAlgorithms WHERE Code = 'ECDSA_P256')
    INSERT INTO licensing.SignatureAlgorithms (Code, StandardName, SecurityFamily)
    VALUES ('ECDSA_P256', N'ECDSA P-256', 'classical');

IF NOT EXISTS (SELECT 1 FROM licensing.SignatureAlgorithms WHERE Code = 'ML_DSA_65')
    INSERT INTO licensing.SignatureAlgorithms (Code, StandardName, SecurityFamily)
    VALUES ('ML_DSA_65', N'ML-DSA-65', 'post_quantum');

IF NOT EXISTS (SELECT 1 FROM licensing.SignatureAlgorithms WHERE Code = 'SLH_DSA_128S')
    INSERT INTO licensing.SignatureAlgorithms (Code, StandardName, SecurityFamily)
    VALUES ('SLH_DSA_128S', N'SLH-DSA-128s', 'post_quantum');

COMMIT TRANSACTION;
GO

