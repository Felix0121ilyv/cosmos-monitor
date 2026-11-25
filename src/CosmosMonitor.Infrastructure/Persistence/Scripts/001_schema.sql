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
