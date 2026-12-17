using Dapper;
using Microsoft.Data.SqlClient;
using Galileo.Models.Security;
using System.Data;

namespace Galileo.DataBaseTier
{
    public class BitacoraDb
    {
        private readonly IConfiguration _config;

        public BitacoraDb(IConfiguration config)
        {
            _config = config;
        }

        public List<BitacoraResultDto> BitacoraObtener(BitacoraRequestDto bitacoraRequestDto)
        {
            (DateTime ini, DateTime fin) = GetDateRange(bitacoraRequestDto);

            using (var connection = new SqlConnection(_config.GetConnectionString("DefaultConnString")))
            {
                    var procedure = "[spSEG_Bitacora_Consulta]";

                    string? detalleValue = null;
                    if (bitacoraRequestDto.Detalle != null)
                    {
                        var detalleTrimmed = bitacoraRequestDto.Detalle.Trim();
                        detalleValue = string.IsNullOrEmpty(detalleTrimmed) ? null : detalleTrimmed;
                    }

                    var values = new
                    {
                        Cliente = bitacoraRequestDto.Cliente,
                        FechaInicio = ini,
                        FechaCorte = fin,
                        Usuario = string.IsNullOrEmpty(bitacoraRequestDto.Usuario) ? null : bitacoraRequestDto.Usuario,
                        Modulo = bitacoraRequestDto.Modulo == 0 ? null : bitacoraRequestDto.Modulo,
                        Movimiento = string.IsNullOrEmpty(bitacoraRequestDto.Movimiento) || bitacoraRequestDto?.Movimiento?.Trim() == "TODOS" ? null : bitacoraRequestDto?.Movimiento,
                        Detalle = detalleValue,
                        AppName = string.IsNullOrEmpty(bitacoraRequestDto?.AppName) ? null : bitacoraRequestDto.AppName,
                        AppVersion = string.IsNullOrEmpty(bitacoraRequestDto?.AppVersion) ? null : bitacoraRequestDto.AppVersion,
                        LogEquipo = string.IsNullOrEmpty(bitacoraRequestDto?.LogEquipo) ? null : bitacoraRequestDto.LogEquipo,
                        LogIP = string.IsNullOrEmpty(bitacoraRequestDto?.LogIP) ? null : bitacoraRequestDto.LogIP,
                        EquipoMAC = string.IsNullOrEmpty(bitacoraRequestDto?.EquipoMAC) ? null : bitacoraRequestDto.EquipoMAC,
                    };
                return connection.Query<BitacoraResultDto>(procedure, values, commandType: CommandType.StoredProcedure).ToList();
            }
        }

        public List<BitacoraResultDto> BitacoraGlobalObtener(BitacoraRequestDto filtros)
        {
            var (inicio, corte) = GetDateRange(filtros);
            using var connection = new SqlConnection(_config.GetConnectionString("DefaultConnString"));
            const string parametrosGlobales = @"
                    SELECT CASE WHEN B.MODULO = '13' THEN 'SEGURIDAD Y USUARIOS'
                                ELSE 'Módulo ' + CONVERT(varchar(20), B.MODULO) END AS ModuloDesc,
                           ISNULL((SELECT TOP 1 U.NOMBRE FROM dbo.US_USUARIOS U WHERE U.USUARIO = B.USUARIO), '') AS UsuarioNombre,
                           B.USUARIO AS Usuario, B.MOVIMIENTO AS Movimiento,
                           B.FECHA_HORA AS Fecha_FORMAT, B.DETALLE AS Detalle,
                           ISNULL(B.APP_NOMBRE, '') AS App_Nombre,
                           ISNULL(B.APP_VERSION, '') AS AppVersion,
                           ISNULL(B.APP_EQUIPO, '') AS App_Equipo,
                           ISNULL(B.EQUIPO_MAC, '') AS Equipo_MAC,
                           ISNULL(B.APP_IP, '') AS App_IP
                    FROM dbo.US_Bitacora B
                    WHERE B.COD_EMPRESA = 0
                      AND B.FECHA_HORA BETWEEN @FechaInicio AND @FechaCorte
                      AND (@Usuario IS NULL OR B.USUARIO = @Usuario)
                      AND (@Modulo IS NULL OR B.MODULO = CONVERT(varchar(20), @Modulo))
                      AND (@Movimiento IS NULL OR CHARINDEX(UPPER(@Movimiento), UPPER(B.MOVIMIENTO)) > 0)
                      AND (@Detalle IS NULL OR CHARINDEX(@Detalle, B.DETALLE) > 0)
                      AND (@AppName IS NULL OR CHARINDEX(@AppName, ISNULL(B.APP_NOMBRE, '')) > 0)
                      AND (@AppVersion IS NULL OR CHARINDEX(@AppVersion, ISNULL(B.APP_VERSION, '')) > 0)
                      AND (@LogEquipo IS NULL OR CHARINDEX(@LogEquipo, ISNULL(B.APP_EQUIPO, '')) > 0)
                      AND (@LogIP IS NULL OR CHARINDEX(@LogIP, ISNULL(B.APP_IP, '')) > 0)
                      AND (@EquipoMAC IS NULL OR CHARINDEX(@EquipoMAC, ISNULL(B.EQUIPO_MAC, '')) > 0)";

            var values = new
            {
                FechaInicio = inicio,
                FechaCorte = corte,
                Usuario = TextoFiltro(filtros.Usuario),
                Modulo = filtros.Modulo is null or 0 ? null : filtros.Modulo,
                Movimiento = string.Equals(filtros.Movimiento?.Trim(), "TODOS", StringComparison.OrdinalIgnoreCase)
                    ? null : TextoFiltro(filtros.Movimiento),
                Detalle = TextoFiltro(filtros.Detalle),
                AppName = TextoFiltro(filtros.AppName),
                AppVersion = TextoFiltro(filtros.AppVersion),
                LogEquipo = TextoFiltro(filtros.LogEquipo),
                LogIP = TextoFiltro(filtros.LogIP),
                EquipoMAC = TextoFiltro(filtros.EquipoMAC),
            };
            return connection.Query<BitacoraResultDto>(parametrosGlobales, values)
                .OrderByDescending(movimiento => movimiento.Fecha_FORMAT).ToList();
        }

        private static string? TextoFiltro(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

        public List<ModuloDto> ModulosObtener()
        {
            using var connection = new SqlConnection(_config.GetConnectionString("DefaultConnString"));
            const string procedure = "[spSEG_Modulos_Consulta]";
            return connection.Query<ModuloDto>(procedure, commandType: CommandType.StoredProcedure).ToList();
        }

        private static (DateTime ini, DateTime fin) GetDateRange(BitacoraRequestDto dto)
        {
            var fechaInicio = dto.FechaInicio?.Date ?? new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
            var fechaCorte = dto.FechaCorte?.Date ?? new DateTime(2100, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

            if (dto.todas == true)
                return (new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2100, 12, 30, 23, 59, 59, DateTimeKind.Unspecified));

            if (dto.todos == true)
                return (fechaInicio, fechaCorte.AddDays(1).AddTicks(-1));

            var horaInicio = dto.HoraInicio?.TimeOfDay ?? TimeSpan.Zero;
            var horaCorte = dto.HoraCorte?.TimeOfDay ?? new TimeSpan(23, 59, 59);
            return (fechaInicio.Add(horaInicio), fechaCorte.Add(horaCorte));
        }


    }
}
