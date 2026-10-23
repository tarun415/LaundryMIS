-- Supervisor logins. A Service Provider creates one Supervisor login per hospital it has an
-- active agreement with. The Supervisor signs in with "Supervisor" + mobile + password and works
-- on that one hospital only. Disable = Tbl_Users.IsActive = 0.
--
-- A Supervisor row keeps HospitalId = 0 and ProviderId = NULL (like a vendor row keeps HospitalId = 0),
-- so the existing hospital / vendor lookups on Tbl_Users never pick it up. Its hospital and vendor
-- are in SupervisorHospitalId / SupervisorProviderId.
--
-- Safe to run more than once. Works on SQL Server 2014+ (no CREATE OR ALTER / DROP IF EXISTS).
-- Run with: sqlcmd -I -i "Add_Supervisor_Logins.sql"

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;   -- needed for the filtered indexes

BEGIN TRAN;

-- 1. Role 5 = Supervisor
IF NOT EXISTS (SELECT 1 FROM dbo.Tbl_Roles WHERE RoleId = 5)
BEGIN
    IF COLUMNPROPERTY(OBJECT_ID('dbo.Tbl_Roles'), 'RoleId', 'IsIdentity') = 1
        EXEC(N'SET IDENTITY_INSERT dbo.Tbl_Roles ON;
               INSERT INTO dbo.Tbl_Roles (RoleId, RoleName) VALUES (5, ''Supervisor'');
               SET IDENTITY_INSERT dbo.Tbl_Roles OFF;');
    ELSE
        INSERT INTO dbo.Tbl_Roles (RoleId, RoleName) VALUES (5, 'Supervisor');
END

-- 2. Columns on Tbl_Users
IF COL_LENGTH('dbo.Tbl_Users', 'Mobile') IS NULL
    ALTER TABLE dbo.Tbl_Users ADD Mobile NVARCHAR(15) NULL;

IF COL_LENGTH('dbo.Tbl_Users', 'SupervisorProviderId') IS NULL
    ALTER TABLE dbo.Tbl_Users ADD SupervisorProviderId INT NULL;

IF COL_LENGTH('dbo.Tbl_Users', 'SupervisorHospitalId') IS NULL
    ALTER TABLE dbo.Tbl_Users ADD SupervisorHospitalId INT NULL;

-- 3. Foreign keys and the "both or neither" rule (dynamic SQL: the columns may be new in this batch)
IF OBJECT_ID(N'dbo.FK_Tbl_Users_SupervisorProvider', N'F') IS NULL
    EXEC(N'ALTER TABLE dbo.Tbl_Users ADD CONSTRAINT FK_Tbl_Users_SupervisorProvider
           FOREIGN KEY (SupervisorProviderId) REFERENCES dbo.tbl_Providers (ProviderId);');

IF OBJECT_ID(N'dbo.FK_Tbl_Users_SupervisorHospital', N'F') IS NULL
    EXEC(N'ALTER TABLE dbo.Tbl_Users ADD CONSTRAINT FK_Tbl_Users_SupervisorHospital
           FOREIGN KEY (SupervisorHospitalId) REFERENCES dbo.tbl_Hospitals (HospitalId);');

IF OBJECT_ID(N'dbo.CK_Tbl_Users_Supervisor', N'C') IS NULL
    EXEC(N'ALTER TABLE dbo.Tbl_Users ADD CONSTRAINT CK_Tbl_Users_Supervisor
           CHECK ((SupervisorProviderId IS NULL AND SupervisorHospitalId IS NULL)
               OR (SupervisorProviderId IS NOT NULL AND SupervisorHospitalId IS NOT NULL));');

-- 4. One Supervisor login per vendor + hospital, and a mobile number used by one login only
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Tbl_Users') AND name = 'UX_Tbl_Users_Supervisor')
    EXEC(N'CREATE UNIQUE INDEX UX_Tbl_Users_Supervisor ON dbo.Tbl_Users (SupervisorProviderId, SupervisorHospitalId)
           WHERE SupervisorHospitalId IS NOT NULL;');

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Tbl_Users') AND name = 'UX_Tbl_Users_Mobile')
    EXEC(N'CREATE UNIQUE INDEX UX_Tbl_Users_Mobile ON dbo.Tbl_Users (Mobile)
           WHERE Mobile IS NOT NULL;');

COMMIT;

PRINT 'Add_Supervisor_Logins.sql done.';
