/*
    Cosmos Monitor — v2: diagnóstico por capas, campana/prioridad, alertas y usuarios.
    Idempotente.
*/

-- Servidor que aloja el sitio/base (auto-referencia; al borrar un servidor, los hijos se desvinculan desde la aplicación).
IF COL_LENGTH(N'dbo.resources', N'parent_id') IS NULL
    ALTER TABLE dbo.resources ADD parent_id INT NULL
        CONSTRAINT fk_resources_parent REFERENCES dbo.resources(id);
GO

-- Campana: prioridad (Low/Medium/High/Critical), activa, silencio temporal y nota.
IF COL_LENGTH(N'dbo.resources', N'priority') IS NULL
    ALTER TABLE dbo.resources ADD priority VARCHAR(10) NOT NULL
        CONSTRAINT df_resources_priority DEFAULT ('Medium')
        CONSTRAINT ck_resources_priority CHECK (priority IN ('Low', 'Medium', 'High', 'Critical'));
GO

IF COL_LENGTH(N'dbo.resources', N'bell_enabled') IS NULL
    ALTER TABLE dbo.resources ADD bell_enabled BIT NOT NULL CONSTRAINT df_resources_bell_enabled DEFAULT (0);
GO

IF COL_LENGTH(N'dbo.resources', N'muted_until') IS NULL
    ALTER TABLE dbo.resources ADD muted_until DATETIMEOFFSET(3) NULL;
GO

IF COL_LENGTH(N'dbo.resources', N'on_call_note') IS NULL
    ALTER TABLE dbo.resources ADD on_call_note NVARCHAR(500) NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_resources_parent' AND object_id = OBJECT_ID(N'dbo.resources'))
    CREATE INDEX ix_resources_parent ON dbo.resources (parent_id);
GO

-- Resultado de cada prueba en la última verificación (para el diagnóstico "qué pasó / qué no").
IF COL_LENGTH(N'dbo.health_states', N'last_probes_json') IS NULL
    ALTER TABLE dbo.health_states ADD last_probes_json NVARCHAR(MAX) NULL;
GO

-- Alertas enviadas al usuario (una por incidente como máximo).
IF OBJECT_ID(N'dbo.alerts', N'U') IS NULL
CREATE TABLE dbo.alerts (
    id               BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT pk_alerts PRIMARY KEY,
    resource_id      INT               NOT NULL CONSTRAINT fk_alerts_resources REFERENCES dbo.resources(id) ON DELETE CASCADE,
    incident_id      BIGINT            NOT NULL CONSTRAINT fk_alerts_incidents REFERENCES dbo.incidents(id),
    priority         VARCHAR(10)       NOT NULL,
    title            NVARCHAR(300)     NOT NULL,
    message          NVARCHAR(4000)    NOT NULL,
    created_at       DATETIMEOFFSET(3) NOT NULL,
    acknowledged_at  DATETIMEOFFSET(3) NULL,
    acknowledged_by  NVARCHAR(50)      NULL,
    resolved_at      DATETIMEOFFSET(3) NULL,
    CONSTRAINT uq_alerts_incident UNIQUE (incident_id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_alerts_resource_open' AND object_id = OBJECT_ID(N'dbo.alerts'))
    CREATE INDEX ix_alerts_resource_open ON dbo.alerts (resource_id, resolved_at);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_alerts_created' AND object_id = OBJECT_ID(N'dbo.alerts'))
    CREATE INDEX ix_alerts_created ON dbo.alerts (created_at);
GO

-- Usuarios del login local. Solo se guarda el hash (PBKDF2) de la contraseña.
IF OBJECT_ID(N'dbo.users', N'U') IS NULL
CREATE TABLE dbo.users (
    id               INT IDENTITY(1,1) NOT NULL CONSTRAINT pk_users PRIMARY KEY,
    username         NVARCHAR(50)      NOT NULL CONSTRAINT uq_users_username UNIQUE,
    password_hash    NVARCHAR(300)     NOT NULL,
    role             VARCHAR(10)       NOT NULL CONSTRAINT ck_users_role CHECK (role IN ('Admin', 'Viewer')),
    failed_attempts  INT               NOT NULL CONSTRAINT df_users_failed_attempts DEFAULT (0),
    locked_until     DATETIMEOFFSET(3) NULL,
    created_at       DATETIMEOFFSET(3) NOT NULL,
    last_login_at    DATETIMEOFFSET(3) NULL
);
GO
