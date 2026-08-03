/* Ejecutar una sola vez con una cuenta autorizada para crear bases de datos. */
IF DB_ID(N'PostQuantumLicensing') IS NULL
BEGIN
    CREATE DATABASE PostQuantumLicensing;
END;
GO

ALTER DATABASE PostQuantumLicensing SET READ_COMMITTED_SNAPSHOT ON;
GO

USE PostQuantumLicensing;
GO

