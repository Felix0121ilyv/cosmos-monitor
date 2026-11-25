/*
    Cosmos Monitor — script COMPLETO de la base de datos CosmosMonitorDB
    ====================================================================
    Para qué sirve:
      Crear la base y todas sus tablas en un SQL Server LOCAL, a mano, sin arrancar la API.
      (La API hace esto mismo sola al arrancar; este archivo es para tenerlo a la vista,
      revisarlo o prepararlo en otra máquina.)

    Cómo ejecutarlo:
      sqlcmd -S localhost -E -i database\CosmosMonitorDB.sql
      o abrirlo en SSMS y pulsar Ejecutar.

    Es seguro ejecutarlo varias veces: solo crea lo que falta y no borra datos.
    No contiene datos: ni recursos, ni usuarios, ni contraseñas. El primer administrador
    se crea desde la pantalla de Cosmos la primera vez.

    Origen: une, en orden, src/CosmosMonitor.Infrastructure/Persistence/Scripts/001 a 004.
    Si se agrega un script nuevo allí, hay que agregarlo también aquí.
    Generado: 20-nov-2026.
*/

IF DB_ID(N'CosmosMonitorDB') IS NULL
    CREATE DATABASE CosmosMonitorDB;
GO

USE CosmosMonitorDB;
GO

-- =====================================================================
-- 001_schema.sql
-- =====================================================================
/*
    Cosmos Monitor — esquema de la base CosmosMonitorDB (SQL Server local).
    Es idempotente: se puede ejecutar varias veces sin dañar nada.
    Todas las fechas se guardan en UTC (DATETIMEOFFSET con offset +00:00).
    Nombres de objetos en inglés; comentarios en español.
*/

-- Inventario de recursos vigilados. Las pruebas se guardan como JSON.
IF OBJECT_ID(N'dbo.resources', N'U') IS NULL
CREATE TABLE dbo.resources (
    id           INT IDENTITY(1,1) NOT NULL CONSTRAINT pk_resources PRIMARY KEY,
    name         NVARCHAR(150)     NOT NULL,
    host         NVARCHAR(255)     NOT NULL,
    kind         VARCHAR(20)       NOT NULL CONSTRAINT ck_resources_kind CHECK (kind IN ('Server', 'Website', 'Database')),
    group_name   NVARCHAR(100)     NULL,
    is_active    BIT               NOT NULL CONSTRAINT df_resources_is_active DEFAULT (1),
    probes_json  NVARCHAR(MAX)     NOT NULL CONSTRAINT ck_resources_probes_json CHECK (ISJSON(probes_json) = 1),
    created_at   DATETIMEOFFSET(3) NOT NULL
);
GO

-- Estado vivo de cada recurso (para retomar tras reiniciar el monitor).
IF OBJECT_ID(N'dbo.health_states', N'U') IS NULL
CREATE TABLE dbo.health_states (
    resource_id      INT               NOT NULL CONSTRAINT pk_health_states PRIMARY KEY
                                       CONSTRAINT fk_health_states_resources REFERENCES dbo.resources(id) ON DELETE CASCADE,
    status           VARCHAR(20)       NOT NULL,
    since            DATETIMEOFFSET(3) NOT NULL,
    failures         INT               NOT NULL,
    successes        INT               NOT NULL,
    last_checked_at  DATETIMEOFFSET(3) NULL,
    last_latency_ms  FLOAT             NULL,
    last_summary     NVARCHAR(1000)    NULL
);
GO

-- Detalle de cada verificación (se guarda pocos días; ver retención).
IF OBJECT_ID(N'dbo.check_results', N'U') IS NULL
CREATE TABLE dbo.check_results (
    id           BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT pk_check_results PRIMARY KEY,
    resource_id  INT               NOT NULL CONSTRAINT fk_check_results_resources REFERENCES dbo.resources(id) ON DELETE CASCADE,
    checked_at   DATETIMEOFFSET(3) NOT NULL,
    outcome      VARCHAR(20)       NOT NULL,
    latency_ms   FLOAT             NULL,
    summary      NVARCHAR(1000)    NOT NULL,
    probes_json  NVARCHAR(MAX)     NOT NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_check_results_resource_time' AND object_id = OBJECT_ID(N'dbo.check_results'))
CREATE INDEX ix_check_results_resource_time ON dbo.check_results (resource_id, checked_at) INCLUDE (outcome, latency_ms);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_check_results_time' AND object_id = OBJECT_ID(N'dbo.check_results'))
CREATE INDEX ix_check_results_time ON dbo.check_results (checked_at);
GO

-- Resumen por hora (se guarda meses; alimenta los gráficos largos y la disponibilidad).
IF OBJECT_ID(N'dbo.hourly_stats', N'U') IS NULL
CREATE TABLE dbo.hourly_stats (
    resource_id     INT               NOT NULL CONSTRAINT fk_hourly_stats_resources REFERENCES dbo.resources(id) ON DELETE CASCADE,
    hour_start      DATETIMEOFFSET(0) NOT NULL,
    checks          INT               NOT NULL,
    ok_checks       INT               NOT NULL,
    latency_sum_ms  FLOAT             NOT NULL,
    latency_count   INT               NOT NULL,
    latency_max_ms  FLOAT             NULL,
    first_check_at  DATETIMEOFFSET(3) NOT NULL,
    CONSTRAINT pk_hourly_stats PRIMARY KEY (resource_id, hour_start)
);
GO

-- Caídas confirmadas.
IF OBJECT_ID(N'dbo.incidents', N'U') IS NULL
CREATE TABLE dbo.incidents (
    id           BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT pk_incidents PRIMARY KEY,
    resource_id  INT               NOT NULL CONSTRAINT fk_incidents_resources REFERENCES dbo.resources(id) ON DELETE CASCADE,
    started_at   DATETIMEOFFSET(3) NOT NULL,
    ended_at     DATETIMEOFFSET(3) NULL,
    cause        NVARCHAR(1000)    NOT NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_incidents_resource' AND object_id = OBJECT_ID(N'dbo.incidents'))
CREATE INDEX ix_incidents_resource ON dbo.incidents (resource_id, ended_at);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_incidents_started' AND object_id = OBJECT_ID(N'dbo.incidents'))
CREATE INDEX ix_incidents_started ON dbo.incidents (started_at);
GO

GO

-- =====================================================================
-- 002_alerts_users.sql
-- =====================================================================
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

GO

-- =====================================================================
-- 003_dependencies.sql
-- =====================================================================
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

GO

-- =====================================================================
-- 004_history.sql
-- =====================================================================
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

GO

PRINT N'CosmosMonitorDB lista.';
GO
