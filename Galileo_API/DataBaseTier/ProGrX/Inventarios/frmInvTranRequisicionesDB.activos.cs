using Dapper;
using Galileo.Models.INV;
using System.Data;

namespace Galileo.DataBaseTier
{
    public partial class FrmInvTranRequisicionesDB
    {
        /// <summary>
        /// Vincula a la requisición los activos elegidos desde la mercadería transitoria.
        /// </summary>
        private static void InvTranRequisiciones_Activos_Vincular(
            IDbConnection connection,
            IDbTransaction transaction,
            int codRequisicion,
            TranRequisicionGuardarRequest request)
        {
            InvTranRequisiciones_Activos_Liberar(connection, transaction, codRequisicion);

            var parametros = new
            {
                CodRequisicion = codRequisicion.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Recibe = request.recibe_user?.Trim() ?? string.Empty,
                Responsable = InvTranRequisiciones_Texto_Opcional(request.responsable_activo)
            };

            foreach (InvReqProduc item in request.productos ?? [])
            {
                if (item.id_control is not > 0)
                {
                    continue;
                }

                connection.Execute(
                    """
                    UPDATE pv_control_activos
                    SET cod_requisicion = @CodRequisicion
                    WHERE id_control = @IdControl
                      AND cod_producto = @CodProducto
                      AND ISNULL(entrega_usuario, '') = ''
                    """,
                    new
                    {
                        parametros.CodRequisicion,
                        IdControl = item.id_control,
                        CodProducto = item.cod_producto.Trim()
                    },
                    transaction);
            }

            connection.Execute(
                """
                UPDATE pv_control_activos
                SET entrega_usuario = @Recibe,
                    activo_usuario = @Responsable
                WHERE cod_requisicion = @CodRequisicion
                """,
                parametros,
                transaction);
        }

        /// <summary>
        /// Libera los activos cuyo producto ya no está en el detalle de la requisición.
        /// </summary>
        private static void InvTranRequisiciones_Activos_Liberar(
            IDbConnection connection,
            IDbTransaction transaction,
            int codRequisicion)
        {
            connection.Execute(
                """
                UPDATE A
                SET cod_requisicion = NULL,
                    entrega_usuario = '',
                    activo_usuario = NULL
                FROM pv_control_activos A
                WHERE A.cod_requisicion = @CodActivo
                  AND NOT EXISTS (
                      SELECT 1
                      FROM pv_requi_detalle D
                      WHERE D.cod_requisicion = @CodRequisicion
                        AND D.cod_producto = A.cod_producto)
                """,
                new
                {
                    CodActivo = codRequisicion.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    CodRequisicion = codRequisicion
                },
                transaction);
        }
    }
}
