IF OBJECT_ID(N'dbo.PGX_GalileoPreferenciasVisuales', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PGX_GalileoPreferenciasVisuales
    (
        UserId int NOT NULL
            CONSTRAINT PK_PGX_GalileoPreferenciasVisuales PRIMARY KEY,
        Preset nvarchar(20) NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_Preset DEFAULT (N'Aura'),
        PrimaryColor nvarchar(20) NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_PrimaryColor DEFAULT (N'blue'),
        SurfaceLight nvarchar(20) NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_SurfaceLight DEFAULT (N'slate'),
        SurfaceDark nvarchar(20) NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_SurfaceDark DEFAULT (N'soho'),
        DarkTheme bit NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_DarkTheme DEFAULT (1),
        MenuMode nvarchar(20) NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_MenuMode DEFAULT (N'static'),
        FontSize nvarchar(20) NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_FontSize DEFAULT (N'normal'),
        ModifiedAtUtc datetime2(3) NOT NULL
            CONSTRAINT DF_PGX_GalileoPreferenciasVisuales_ModifiedAtUtc
            DEFAULT (SYSUTCDATETIME())
    );
END
GO

CREATE OR ALTER PROCEDURE dbo.spSEG_W_GalileoPreferenciasVisuales_Obtener
    @UserId int
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        Preset,
        PrimaryColor AS [Primary],
        SurfaceLight,
        SurfaceDark,
        DarkTheme,
        MenuMode,
        FontSize
    FROM dbo.PGX_GalileoPreferenciasVisuales
    WHERE UserId = @UserId;
END
GO

CREATE OR ALTER PROCEDURE dbo.spSEG_W_GalileoPreferenciasVisuales_Guardar
    @UserId int,
    @Preset nvarchar(20),
    @Primary nvarchar(20),
    @SurfaceLight nvarchar(20),
    @SurfaceDark nvarchar(20),
    @DarkTheme bit,
    @MenuMode nvarchar(20),
    @FontSize nvarchar(20)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    IF EXISTS
    (
        SELECT 1
        FROM dbo.PGX_GalileoPreferenciasVisuales WITH (UPDLOCK, HOLDLOCK)
        WHERE UserId = @UserId
    )
    BEGIN
        UPDATE dbo.PGX_GalileoPreferenciasVisuales
        SET
            Preset = @Preset,
            PrimaryColor = @Primary,
            SurfaceLight = @SurfaceLight,
            SurfaceDark = @SurfaceDark,
            DarkTheme = @DarkTheme,
            MenuMode = @MenuMode,
            FontSize = @FontSize,
            ModifiedAtUtc = SYSUTCDATETIME()
        WHERE UserId = @UserId;
    END
    ELSE
    BEGIN
        INSERT INTO dbo.PGX_GalileoPreferenciasVisuales
        (
            UserId,
            Preset,
            PrimaryColor,
            SurfaceLight,
            SurfaceDark,
            DarkTheme,
            MenuMode,
            FontSize
        )
        VALUES
        (
            @UserId,
            @Preset,
            @Primary,
            @SurfaceLight,
            @SurfaceDark,
            @DarkTheme,
            @MenuMode,
            @FontSize
        );
    END

    COMMIT TRANSACTION;
END
GO
