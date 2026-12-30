using Dapper;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.INV;
using System.Data;
using System.Globalization;

namespace Galileo.DataBaseTier
{
    public partial class FrmInvProductosDB
    {
        #region Carga masiva

        private const int CargaMaximoFilas = 1000;
        private const string CargaFilaValida = "Listo para crear";
        private const string CargaFilaCreada = "Producto creado";

        private const decimal CargaMaximoMonto = 99999999999.99m;
        private const decimal CargaMaximoCantidad = 99999999.99m;
        private const decimal CargaMaximoImpuesto = 100m;
        private const decimal CargaMaximoUtilidad = 999.99m;

        private static readonly string[] CargaTiposProducto = { "P", "S", "A", "R" };

        /// <summary>Fila ya validada: el producto a insertar y el resultado que se devuelve.</summary>
        private sealed record CargaFila(ProductoDto? Producto, ProductoCargaResultadoDto Resultado);

        /// <summary>
        /// Obtiene los catálogos cuyos códigos usa la plantilla de carga masiva.
        /// </summary>
        /// <param name="CodEmpresa">Código de la empresa.</param>
        /// <returns>Líneas con sublíneas, marcas y unidades.</returns>
        public ErrorDto<ProductoCargaCatalogosDto> Producto_Carga_Catalogos_Obtener(int CodEmpresa)
        {
            var result = DbHelper.WithConn(CreatePortalDb(), CodEmpresa, ObtenerCatalogosCarga);

            return result.Code == 0
                ? DbHelper.CreateOkResponse(result.Result ?? new ProductoCargaCatalogosDto())
                : DbHelper.CreateErrorResponse(
                    result.Description ?? "Error al obtener los catálogos de la carga.",
                    result.Code.GetValueOrDefault(-1),
                    new ProductoCargaCatalogosDto());
        }

        /// <summary>
        /// Valida las filas de la plantilla sin crear productos.
        /// </summary>
        /// <param name="CodEmpresa">Código de la empresa.</param>
        /// <param name="request">Filas de la plantilla.</param>
        /// <returns>Resultado de la validación por fila.</returns>
        public ErrorDto<List<ProductoCargaResultadoDto>> Producto_Carga_Validar(int CodEmpresa, ProductoCargaRequest request)
        {
            var validacion = ValidarFilasCarga(CodEmpresa, request);

            return validacion.Code == 0
                ? DbHelper.CreateOkResponse(validacion.Result!.Select(f => f.Resultado).ToList())
                : DbHelper.CreateErrorResponse(validacion.Description ?? "Error al validar la carga.", validacion.Code.GetValueOrDefault(-1), new List<ProductoCargaResultadoDto>());
        }

        /// <summary>
        /// Crea los productos de las filas válidas. Una fila con error no detiene las demás.
        /// </summary>
        /// <param name="CodEmpresa">Código de la empresa.</param>
        /// <param name="request">Filas de la plantilla.</param>
        /// <returns>Resultado de la creación por fila.</returns>
        public ErrorDto<List<ProductoCargaResultadoDto>> Producto_Carga_Procesar(int CodEmpresa, ProductoCargaRequest request)
        {
            var validacion = ValidarFilasCarga(CodEmpresa, request);
            if (validacion.Code != 0)
            {
                return DbHelper.CreateErrorResponse(validacion.Description ?? "Error al procesar la carga.", validacion.Code.GetValueOrDefault(-1), new List<ProductoCargaResultadoDto>());
            }

            var filas = validacion.Result!;

            // Primero los códigos digitados, para que el consecutivo automático no los ocupe.
            foreach (var fila in filas.Where(f => f.Producto != null).OrderBy(f => f.Producto?.Cod_Producto.Length == 0))
            {
                var insercion = Producto_Insertar(CodEmpresa, fila.Producto!);
                fila.Resultado.Valido = insercion.Code == 0;
                fila.Resultado.Codigo = insercion.Code == 0 ? insercion.Result ?? string.Empty : fila.Resultado.Codigo;
                fila.Resultado.Mensaje = insercion.Code == 0 ? CargaFilaCreada : insercion.Description ?? "No se pudo crear el producto.";
            }

            return DbHelper.CreateOkResponse(filas.Select(f => f.Resultado).ToList());
        }

        private static ProductoCargaCatalogosDto ObtenerCatalogosCarga(IDbConnection connection) => new()
        {
            Sublineas = connection.Query<ProductoCargaSublineaDto>(
                @"select CONVERT(VARCHAR(10), C.COD_PRODCLAS) as Linea, RTRIM(C.DESCRIPCION) as Linea_Descripcion,
                         CONVERT(VARCHAR(10), S.COD_LINEA_SUB) as Sublinea, RTRIM(S.DESCRIPCION) as Sublinea_Descripcion,
                         ISNULL(S.CABYS, '') as Cabys, case when S.ACTIVO = 1 then 'S' else 'N' end as Activo
                  from PV_PROD_CLASIFICA C
                  inner join PV_PROD_CLASIFICA_SUB S on S.COD_PRODCLAS = C.COD_PRODCLAS
                  order by C.COD_PRODCLAS, S.COD_LINEA_SUB").ToList(),
            Marcas = connection.Query<ProductoCargaCatalogoDto>(
                "select RTRIM(COD_MARCA) as Codigo, RTRIM(DESCRIPCION) as Descripcion from PV_MARCAS where ACTIVO = 1 order by COD_MARCA").ToList(),
            Unidades = connection.Query<ProductoCargaCatalogoDto>(
                "select RTRIM(COD_UNIDAD) as Codigo, RTRIM(DESCRIPCION) as Descripcion from PV_UNIDADES where ACTIVO = 1 order by COD_UNIDAD").ToList()
        };

        private ErrorDto<List<CargaFila>> ValidarFilasCarga(int CodEmpresa, ProductoCargaRequest? request)
        {
            var filas = request?.Filas;
            if (filas is null || filas.Count == 0 || filas.Count > CargaMaximoFilas || string.IsNullOrWhiteSpace(request!.Usuario))
            {
                return DbHelper.CreateErrorResponse(
                    $"Debe indicar el usuario y entre 1 y {CargaMaximoFilas} filas.", -2, new List<CargaFila>());
            }

            var result = DbHelper.WithConn(CreatePortalDb(), CodEmpresa, connection =>
            {
                var catalogos = ObtenerCatalogosCarga(connection);
                var codigos = filas.Select(f => CargaCodigo(f.Codigo)).Where(c => c.Length > 0).ToList();
                var existentes = connection.Query<string>(
                    "select RTRIM(COD_PRODUCTO) from PV_PRODUCTOS where COD_PRODUCTO in @codigos",
                    new { codigos });

                return ValidarFilas(filas, catalogos, existentes, request.Usuario.Trim());
            });

            return result.Code == 0
                ? DbHelper.CreateOkResponse(result.Result ?? new List<CargaFila>())
                : DbHelper.CreateErrorResponse(result.Description ?? "Error al validar la carga.", result.Code.GetValueOrDefault(-1), new List<CargaFila>());
        }

        private static List<CargaFila> ValidarFilas(
            List<ProductoCargaFilaDto> filas,
            ProductoCargaCatalogosDto catalogos,
            IEnumerable<string> codigosExistentes,
            string usuario)
        {
            var existentes = new HashSet<string>(codigosExistentes, StringComparer.OrdinalIgnoreCase);
            var enArchivo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            return filas.Select(fila =>
            {
                var errores = new List<string>();
                var producto = CrearProductoCarga(fila, catalogos, usuario, errores);
                var codigo = producto.Cod_Producto;

                if (existentes.Contains(codigo))
                {
                    errores.Add("El código ya existe en el catálogo.");
                }
                else if (codigo.Length > 0 && !enArchivo.Add(codigo))
                {
                    errores.Add("El código está repetido en el archivo.");
                }

                var resultado = new ProductoCargaResultadoDto
                {
                    Fila = fila.Fila ?? 0,
                    Codigo = codigo,
                    Descripcion = producto.Descripcion,
                    Valido = errores.Count == 0,
                    Mensaje = errores.Count == 0 ? CargaFilaValida : string.Join(" ", errores)
                };

                return new CargaFila(resultado.Valido ? producto : null, resultado);
            }).ToList();
        }

        private static ProductoDto CrearProductoCarga(
            ProductoCargaFilaDto fila,
            ProductoCargaCatalogosDto catalogos,
            string usuario,
            List<string> errores)
        {
            var sublinea = BuscarSublineaCarga(fila, catalogos, errores);
            var costo = CargaNumero(fila.Costo, "COSTO", CargaMaximoMonto, errores);
            var precio = CargaNumero(fila.Precio, "PRECIO", CargaMaximoMonto, errores);
            var calculaInventario = CargaOpcion(fila.Calcula_Inventario, "N", new[] { "S", "N" }, "CALCULA_INVENTARIO", errores);
            var cabys = CargaTexto(fila.Cabys, 50, "CABYS", errores);
            var descripcion = CargaTexto(fila.Descripcion, 60, "DESCRIPCION", errores);
            if (descripcion.Length == 0)
            {
                errores.Add("La descripción es requerida.");
            }

            return new ProductoDto
            {
                Cod_Producto = CargaTexto(CargaCodigo(fila.Codigo), 20, "CODIGO", errores),
                Descripcion = descripcion,
                Cod_Prodclas = int.TryParse(sublinea?.Linea, out var linea) ? linea : 0,
                Cod_Linea_Sub = sublinea?.Sublinea ?? string.Empty,
                Cod_Marca = CargaCatalogo(fila.Marca, catalogos.Marcas, "MARCA", errores),
                Cod_Unidad = CargaCatalogo(fila.Unidad, catalogos.Unidades, "UNIDAD", errores),
                Tipo_Producto = CargaOpcion(fila.Tipo, "P", CargaTiposProducto, "TIPO", errores),
                Estado = "A",
                Cod_Barras = CargaTexto(fila.Codigo_Barras, 30, "CODIGO_BARRAS", errores),
                Cabys = cabys.Length > 0 ? cabys : sublinea?.Cabys ?? string.Empty,
                Modelo = CargaTexto(fila.Modelo, 20, "MODELO", errores),
                Observacion = CargaTexto(fila.Observacion, 255, "OBSERVACION", errores),
                Costo_Regular = costo,
                Precio_Regular = precio,
                Porc_Utilidad = CargaUtilidad(costo, precio, errores),
                Impuesto_Ventas = CargaNumero(fila.Impuesto_Ventas, "IMPUESTO_VENTAS", CargaMaximoImpuesto, errores),
                Inventario_Calcula = calculaInventario,
                Inventario_Calculabool = calculaInventario == "S",
                Inventario_Minimo = CargaNumero(fila.Inventario_Minimo, "INVENTARIO_MINIMO", CargaMaximoCantidad, errores),
                Inventario_Maximo = CargaNumero(fila.Inventario_Maximo, "INVENTARIO_MAXIMO", CargaMaximoCantidad, errores),
                User_Crea = usuario,
                User_Modifica = usuario,
                Lotes = 0,
                Lotesbool = false,
                Comision_Monto = 0,
                Comision_Unidad = 0,
                Impuesto_Consumo = 0,
                Fracciones = 0,
                Precio_Compra = 0,
                Descuento_Valor = 0,
                Existencia = 0,
                Tipo_Cambio = 0,
                Similar = 0
            };
        }

        /// <summary>El código vacío o "0" solicita el consecutivo automático.</summary>
        private static string CargaCodigo(string? valor)
        {
            var codigo = valor?.Trim() ?? string.Empty;
            return codigo == "0" ? string.Empty : codigo;
        }

        private static ProductoCargaSublineaDto? BuscarSublineaCarga(
            ProductoCargaFilaDto fila,
            ProductoCargaCatalogosDto catalogos,
            List<string> errores)
        {
            var sublinea = catalogos.Sublineas.Find(s =>
                s.Linea == fila.Linea?.Trim() && s.Sublinea == fila.Sublinea?.Trim());
            if (sublinea is null)
            {
                errores.Add("La LINEA y SUBLINEA no existen o no corresponden entre sí.");
            }

            return sublinea;
        }

        private static string CargaCatalogo(string? valor, List<ProductoCargaCatalogoDto> catalogo, string columna, List<string> errores)
        {
            var codigo = valor?.Trim() ?? string.Empty;
            var item = catalogo.Find(c => string.Equals(c.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                errores.Add($"El código de {columna} no existe o está inactivo.");
            }

            return item?.Codigo ?? codigo;
        }

        private static string CargaTexto(string? valor, int maximo, string columna, List<string> errores)
        {
            var texto = valor?.Trim() ?? string.Empty;
            if (texto.Length > maximo)
            {
                errores.Add($"{columna} admite máximo {maximo} caracteres.");
            }

            return texto;
        }

        private static string CargaOpcion(string? valor, string porDefecto, string[] opciones, string columna, List<string> errores)
        {
            var opcion = string.IsNullOrWhiteSpace(valor) ? porDefecto : valor.Trim().ToUpperInvariant();
            if (!opciones.Contains(opcion))
            {
                errores.Add($"{columna} debe ser {string.Join(", ", opciones)}.");
            }

            return opcion;
        }

        /// <summary>Acepta punto decimal y sin separador de miles, para no malinterpretar una coma.</summary>
        private static decimal CargaNumero(string? valor, string columna, decimal maximo, List<string> errores)
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                return 0;
            }

            if (decimal.TryParse(valor.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var numero)
                && numero >= 0 && numero <= maximo)
            {
                return Math.Round(numero, 2);
            }

            errores.Add($"{columna} debe ser un número entre 0 y {maximo.ToString(CultureInfo.InvariantCulture)}, con punto decimal.");
            return 0;
        }

        private static decimal CargaUtilidad(decimal costo, decimal precio, List<string> errores)
        {
            if (costo <= 0 || precio <= 0)
            {
                return 0;
            }

            var utilidad = Math.Round(((precio / costo) - 1) * 100, 2);
            if (Math.Abs(utilidad) <= CargaMaximoUtilidad)
            {
                return utilidad;
            }

            errores.Add("La utilidad entre COSTO y PRECIO supera el 999.99 %.");
            return 0;
        }

        #endregion
    }
}
