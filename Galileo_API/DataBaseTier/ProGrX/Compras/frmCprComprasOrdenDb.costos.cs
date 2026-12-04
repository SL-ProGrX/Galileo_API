using Dapper;
using Galileo.Models.CPR;
using Galileo.Models.ERROR;
using System.Data;

namespace Galileo.DataBaseTier
{
    public partial class FrmCprComprasOrdenDB
    {
        // ===========================
        //  COSTO PROMEDIO PONDERADO
        // ===========================

        /// <summary>
        /// Datos del artículo antes de la compra y totales que ingresa la compra.
        /// </summary>
        private sealed record CostoArticuloBase(
            string CodProducto,
            decimal Existencia,
            decimal CostoActual,
            decimal Cantidad,
            decimal Importe,
            decimal UltimoPrecio);

        /// <summary>
        /// Obtiene existencia y costo de los artículos que ingresan. Debe llamarse antes de afectar el inventario.
        /// </summary>
        private ErrorDto<List<CostoArticuloBase>> CostosBase_Obtener(int codEmpresa, ComprasOrdenDatos orden)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                EnsureOpen(conn);

                const string sqlFecha = "SELECT CONVERT(varchar(8), dbo.MyGetdate(), 112)";
                var fechaCorte = conn.QuerySingle<string>(sqlFecha);

                return orden.lineas
                    .Where(l => l.cantidad > 0)
                    .GroupBy(l => l.cod_producto)
                    .Select(g => new CostoArticuloBase(
                        g.Key,
                        ExistenciaTotal_Obtener(conn, g.Key, fechaCorte, orden.genera_user),
                        CostoRegular_Obtener(conn, g.Key),
                        g.Sum(l => (decimal)l.cantidad),
                        g.Sum(l => l.cantidad * Convert.ToDecimal(l.precio)),
                        Convert.ToDecimal(g.Last().precio)))
                    .ToList();
            });
        }

        /// <summary>
        /// Existencia del artículo sumando todas las bodegas, igual que la pestaña Existencias del producto.
        /// </summary>
        private static decimal ExistenciaTotal_Obtener(IDbConnection conn, string codProducto, string fechaCorte, string usuario)
        {
            const string sqlBodegas = "SELECT cod_bodega FROM pv_bodegas";

            return conn.Query<string>(sqlBodegas)
                .ToList()
                .Sum(bodega => conn.QueryFirstOrDefault<decimal>(
                    "spINVProcesoProd",
                    new { CodProd = codProducto, Bodega = bodega, Fecha = fechaCorte, Usuario = usuario, Muestra = 1 },
                    commandType: CommandType.StoredProcedure));
        }

        private static decimal CostoRegular_Obtener(IDbConnection conn, string codProducto)
        {
            const string sql = "SELECT ISNULL(costo_regular,0) FROM pv_productos WHERE cod_producto = @CodProducto";
            return conn.QueryFirstOrDefault<decimal>(sql, new { CodProducto = codProducto });
        }

        /// <summary>
        /// Actualiza el costo regular según el parámetro de inventarios: última compra o promedio ponderado.
        /// </summary>
        private ErrorDto CostoArticulos_Actualiza(int codEmpresa, List<CostoArticuloBase> articulos)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                EnsureOpen(conn);

                const string sqlParametro = "SELECT TOP 1 ISNULL(chk_costo_ultComp,0) FROM pv_parametros_mod";
                const string sqlActualiza = "UPDATE pv_productos SET costo_regular = @Costo WHERE cod_producto = @CodProducto";

                var usaUltimaCompra = conn.QueryFirstOrDefault<int>(sqlParametro) == 1;

                foreach (var articulo in articulos)
                {
                    var costo = usaUltimaCompra ? articulo.UltimoPrecio : CalcularCostoPromedio(articulo);
                    conn.Execute(sqlActualiza, new { Costo = costo, articulo.CodProducto });
                }

                return DbHelper.OkResponse("ok");
            }).Result ?? DbHelper.ErrorResponse(ErrorLiteral, -1);
        }

        /// <summary>
        /// (existencia * costo actual + importe de la compra) / (existencia + cantidad comprada).
        /// Sin existencia previa, el costo es el de la nueva compra.
        /// </summary>
        private static decimal CalcularCostoPromedio(CostoArticuloBase articulo)
        {
            var existencia = Math.Max(articulo.Existencia, 0);
            var valorTotal = (existencia * articulo.CostoActual) + articulo.Importe;

            return Math.Round(valorTotal / (existencia + articulo.Cantidad), 2, MidpointRounding.AwayFromZero);
        }
    }
}
