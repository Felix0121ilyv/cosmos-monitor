/*
    Cosmos Monitor — dependencias entre recursos (ej. la app Bitácora depende de su base de datos).
    Permite deducir el estado de una dependencia que no se vigila directamente (en pausa / permiso pendiente).
    Idempotente.
*/

IF COL_LENGTH(N'dbo.resources', N'depends_on_id') IS NULL
    ALTER TABLE dbo.resources ADD depends_on_id INT NULL
        CONSTRAINT fk_resources_depends_on REFERENCES dbo.resources(id);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_resources_depends_on' AND object_id = OBJECT_ID(N'dbo.resources'))
    CREATE INDEX ix_resources_depends_on ON dbo.resources (depends_on_id);
GO
