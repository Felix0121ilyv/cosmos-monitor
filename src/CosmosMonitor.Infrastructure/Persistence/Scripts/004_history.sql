/*
    Cosmos Monitor — historial (bitácora) de caídas que no se pierde.

    - resource_name / resource_host: copia del nombre y la dirección al momento de la caída,
      para que el registro siga legible aunque el recurso se renombre o se borre.
    - recovery_summary: qué respondió cuando el recurso volvió.
    - resource_id pasa a aceptar NULL y la FK pasa a ON DELETE SET NULL:
      borrar un recurso del inventario ya NO borra su historial de caídas.

    No crea tablas nuevas. Idempotente (se aplica en cada arranque sin repetir cambios).
*/

IF COL_LENGTH(N'dbo.incidents', N'resource_name') IS NULL
    ALTER TABLE dbo.incidents ADD resource_name NVARCHAR(150) NULL;
GO

IF COL_LENGTH(N'dbo.incidents', N'resource_host') IS NULL
    ALTER TABLE dbo.incidents ADD resource_host NVARCHAR(255) NULL;
GO

IF COL_LENGTH(N'dbo.incidents', N'recovery_summary') IS NULL
    ALTER TABLE dbo.incidents ADD recovery_summary NVARCHAR(1000) NULL;
GO

-- Completar la copia de nombre y dirección en las caídas ya registradas.
UPDATE i
   SET i.resource_name = COALESCE(i.resource_name, r.name),
       i.resource_host = COALESCE(i.resource_host, r.host)
  FROM dbo.incidents i
  JOIN dbo.resources r ON r.id = i.resource_id
 WHERE i.resource_name IS NULL OR i.resource_host IS NULL;
GO

-- resource_id con NULL permitido y FK que conserva el historial al borrar el recurso.
IF EXISTS (SELECT 1 FROM sys.foreign_keys
            WHERE name = N'fk_incidents_resources' AND parent_object_id = OBJECT_ID(N'dbo.incidents')
              AND delete_referential_action <> 2 /* SET NULL */)
BEGIN
    ALTER TABLE dbo.incidents DROP CONSTRAINT fk_incidents_resources;
END
GO

IF EXISTS (SELECT 1 FROM sys.columns
            WHERE object_id = OBJECT_ID(N'dbo.incidents') AND name = N'resource_id' AND is_nullable = 0)
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_incidents_resource' AND object_id = OBJECT_ID(N'dbo.incidents'))
        DROP INDEX ix_incidents_resource ON dbo.incidents;
    ALTER TABLE dbo.incidents ALTER COLUMN resource_id INT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_incidents_resource' AND object_id = OBJECT_ID(N'dbo.incidents'))
    CREATE INDEX ix_incidents_resource ON dbo.incidents (resource_id, ended_at);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'fk_incidents_resources' AND parent_object_id = OBJECT_ID(N'dbo.incidents'))
    ALTER TABLE dbo.incidents ADD CONSTRAINT fk_incidents_resources
        FOREIGN KEY (resource_id) REFERENCES dbo.resources(id) ON DELETE SET NULL;
GO

-- Para listar el historial por fecha.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_incidents_started' AND object_id = OBJECT_ID(N'dbo.incidents'))
    CREATE INDEX ix_incidents_started ON dbo.incidents (started_at DESC);
GO
