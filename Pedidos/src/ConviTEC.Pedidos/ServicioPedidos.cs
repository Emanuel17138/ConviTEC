using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Dominio;

namespace ConviTEC.Pedidos;

/// Coordina un pedido de principio a fin: elige las sedes proveedoras con el catálogo global, valida la ruta,
/// reserva y confirma el stock, lo entrega a Rutas y registra la venta en Ventas.
/// Las colecciones son arreglos propios (sin List ni LINQ). Todo cambio de estado se guarda antes de
/// llamar a otro módulo, de modo que un reinicio pueda recuperar lo que quedó a medias.
public sealed class ServicioPedidos
{
    private sealed class GrupoProveedor
    {
        public string SedeId = string.Empty;
        public LineaReserva[] Lineas = Array.Empty<LineaReserva>();

        /// La reserva se confirmó con un resultado OK.
        public bool Reservada;

        /// No se sabe si la reserva quedó hecha (se perdió la respuesta): se libera por seguridad.
        public bool Incierta;

        public bool Confirmada;
    }

    private readonly string _sede;
    private readonly IRepositorioPedidos _repo;
    private readonly IClienteStockPedidos _stock;
    private readonly IClienteRutasPedido _rutas;
    private readonly IConsultaCatalogoPedidos _catalogo;
    private readonly IPuertoVentasPedidos _ventas;
    private readonly Func<DateTimeOffset> _reloj;

    // Protege el arreglo de pedidos y su archivo. Nunca se mantiene mientras se espera a otro módulo.
    private readonly SemaphoreSlim _datos = new SemaphoreSlim(1, 1);
    private Pedido[] _pedidos = Array.Empty<Pedido>();

    public ServicioPedidos(
        string sede, IRepositorioPedidos repo, IClienteStockPedidos stock, IClienteRutasPedido rutas,
        IConsultaCatalogoPedidos catalogo, IPuertoVentasPedidos ventas, Func<DateTimeOffset>? reloj = null)
    {
        if (string.IsNullOrWhiteSpace(sede)) throw new ArgumentException("La sede es obligatoria.", nameof(sede));
        _sede = sede;
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _stock = stock ?? throw new ArgumentNullException(nameof(stock));
        _rutas = rutas ?? throw new ArgumentNullException(nameof(rutas));
        _catalogo = catalogo ?? throw new ArgumentNullException(nameof(catalogo));
        _ventas = ventas ?? throw new ArgumentNullException(nameof(ventas));
        _reloj = reloj ?? (() => DateTimeOffset.Now);
    }

    public string Sede => _sede;

    public async Task InicializarAsync(CancellationToken ct = default)
    {
        Pedido[] cargados = await _repo.CargarAsync(ct);
        for (int i = 0; i < cargados.Length; i++)
        {
            if (cargados[i].SedeOrigenId != _sede)
            {
                throw new InvalidOperationException(
                    "El archivo de pedidos tiene el pedido " + cargados[i].PedidoId + " de la sede '"
                    + cargados[i].SedeOrigenId + "', no de '" + _sede + "'.");
            }
        }
        await _datos.WaitAsync(ct);
        try { _pedidos = cargados; }
        finally { _datos.Release(); }
    }

    // ───────────────────────────── Crear el pedido ─────────────────────────────

    /// <returns>El pedido y si ya existía (reintento de la misma solicitud).</returns>
    public async Task<(Pedido Pedido, bool Existente)> CrearPedidoAsync(
        string solicitudId, string destino, LineaSolicitada[] solicitadas, CancellationToken ct = default)
    {
        Validar(solicitudId, destino, solicitadas);

        Pedido? previo = await BuscarSolicitudAsync(solicitudId, destino, solicitadas, ct);
        if (previo != null) return (previo, true);

        ProductoCatalogo[] catalogo = await _catalogo.ConsultarAsync(ct);
        LineaPedido[] lineas = ConstruirLineas(solicitadas, catalogo);
        AsignacionPedido[]? asignaciones = Asignar(lineas, catalogo);

        Pedido pedido = new Pedido
        {
            PedidoId = Guid.NewGuid().ToString(),
            SolicitudId = solicitudId,
            SedeOrigenId = _sede,
            DestinoId = destino,
            FechaCreacion = _reloj(),
            Lineas = lineas,
            Asignaciones = asignaciones ?? Array.Empty<AsignacionPedido>(),
            Estado = EstadoPedido.Reservando,
            MensajeEstado = "Reservando el stock."
        };

        if (asignaciones == null)
        {
            pedido.Estado = EstadoPedido.Cancelado;
            pedido.MotivoCodigo = CodigosMotivo.StockInsuficiente;
            pedido.MensajeEstado = "Ninguna combinación de sedes tiene disponibles todas las unidades pedidas.";
        }
        else
        {
            // Un destino sin camino es definitivo y se detecta antes de tocar el stock. Si Rutas no responde, no se
            // crea nada y la web puede reintentar la misma solicitud.
            bool alcanzable = await ConsultarRutaAsync(destino, ct);
            if (!alcanzable)
            {
                pedido.Estado = EstadoPedido.Cancelado;
                pedido.MotivoCodigo = CodigosMotivo.DestinoInalcanzable;
                pedido.MensajeEstado = "No hay camino desde la sede de origen hasta el destino indicado.";
            }
        }

        bool iniciaReservas = pedido.Estado == EstadoPedido.Reservando;
        Pedido? carrera = await AgregarAsync(pedido, solicitudId, destino, solicitadas, ct);
        if (carrera != null) return (carrera, true);

        if (iniciaReservas)
        {
            // Una vez creado, el trámite sigue aunque el cliente HTTP se desconecte.
            await EjecutarReservasAsync(pedido.PedidoId, CancellationToken.None);
        }

        return (await ObtenerAsync(pedido.PedidoId, CancellationToken.None), false);
    }

    private async Task<bool> ConsultarRutaAsync(string destino, CancellationToken ct)
    {
        try
        {
            return await _rutas.ExisteRutaAsync(_sede, destino, ct);
        }
        catch (ErrorPedidos)
        {
            throw;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.RutasNoDisponible,
                "No se pudo validar la ruta: " + e.Message);
        }
    }

    private async Task<Pedido?> BuscarSolicitudAsync(
        string solicitudId, string destino, LineaSolicitada[] solicitadas, CancellationToken ct)
    {
        await _datos.WaitAsync(ct);
        try
        {
            for (int i = 0; i < _pedidos.Length; i++)
            {
                if (_pedidos[i].SolicitudId != solicitudId) continue;
                if (!MismaSolicitud(_pedidos[i], destino, solicitadas))
                {
                    throw new ErrorPedidos(TipoError.Conflicto, "CLAVE_REUTILIZADA",
                        "La solicitud ya se usó con otro destino o con otros productos.");
                }
                return Copiar(_pedidos[i]);
            }
            return null;
        }
        finally { _datos.Release(); }
    }

    /// Agrega el pedido y lo guarda. Si otra petición con la misma solicitud llegó antes, devuelve ese pedido.
    private async Task<Pedido?> AgregarAsync(
        Pedido pedido, string solicitudId, string destino, LineaSolicitada[] solicitadas, CancellationToken ct)
    {
        await _datos.WaitAsync(ct);
        try
        {
            for (int i = 0; i < _pedidos.Length; i++)
            {
                if (_pedidos[i].SolicitudId != solicitudId) continue;
                if (!MismaSolicitud(_pedidos[i], destino, solicitadas))
                {
                    throw new ErrorPedidos(TipoError.Conflicto, "CLAVE_REUTILIZADA",
                        "La solicitud ya se usó con otro destino o con otros productos.");
                }
                return Copiar(_pedidos[i]);
            }
            Pedido[] nuevo = new Pedido[_pedidos.Length + 1];
            Array.Copy(_pedidos, nuevo, _pedidos.Length);
            nuevo[nuevo.Length - 1] = pedido;
            await _repo.GuardarAsync(nuevo, ct);
            _pedidos = nuevo;
            return null;
        }
        finally { _datos.Release(); }
    }

    // ─────────────────────────── Reservar, confirmar, cancelar ───────────────────────────

    private async Task EjecutarReservasAsync(string pedidoId, CancellationToken ct)
    {
        Pedido pedido = await ObtenerAsync(pedidoId, ct);
        GrupoProveedor[] grupos = Agrupar(pedido);

        for (int i = 0; i < grupos.Length; i++)
        {
            ResultadoStock? r = await IntentarAsync(() => _stock.ReservarAsync(pedidoId, grupos[i].SedeId, grupos[i].Lineas, ct));
            if (r != null && Aceptado(r, EstadoReserva.Reservada))
            {
                grupos[i].Reservada = true;
                continue;
            }

            string codigo = r == null ? CodigosMotivo.InventarioNoDisponible
                : r.Codigo == CodigosResultado.StockInsuficiente ? CodigosMotivo.StockInsuficiente
                : CodigosMotivo.ReservaRechazada;
            string motivo = r == null
                ? "La sede " + grupos[i].SedeId + " no respondió a la reserva."
                : "La sede " + grupos[i].SedeId + " rechazó la reserva: " + r.Mensaje;
            // Si no hubo respuesta, la reserva pudo quedar hecha: se libera igual.
            grupos[i].Incierta = r == null;
            await CancelarAsync(pedidoId, grupos, codigo, motivo, ct);
            return;
        }

        await CambiarAsync(pedidoId, p =>
        {
            p.Estado = EstadoPedido.Confirmando;
            p.MensajeEstado = "Confirmando el stock reservado.";
        }, ct);
        await ConfirmarGruposAsync(pedidoId, grupos, ct);
    }

    private async Task ConfirmarGruposAsync(string pedidoId, GrupoProveedor[] grupos, CancellationToken ct)
    {
        for (int i = 0; i < grupos.Length; i++)
        {
            ResultadoStock? r = await IntentarAsync(() => _stock.ConfirmarAsync(pedidoId, grupos[i].SedeId, ct));
            if (r != null && Aceptado(r, EstadoReserva.Confirmada))
            {
                grupos[i].Confirmada = true;
                continue;
            }

            // El contrato de stock no permite deshacer una confirmación ya aplicada: se liberan las que siguen
            // reservadas y el pedido queda para conciliación manual. No se declara cancelado falsamente.
            for (int j = i; j < grupos.Length; j++)
            {
                if (!grupos[j].Confirmada) await IntentarLiberarAsync(pedidoId, grupos[j].SedeId, ct);
            }
            await CambiarAsync(pedidoId, p =>
            {
                p.Estado = EstadoPedido.RequiereRevision;
                p.MotivoCodigo = CodigosMotivo.ConfirmacionParcial;
                p.MensajeEstado = "Falló la confirmación en " + grupos[i].SedeId
                    + ". Se requiere conciliación: puede existir descuento parcial de stock.";
            }, ct);
            return;
        }

        await CambiarAsync(pedidoId, p =>
        {
            p.Estado = EstadoPedido.PendienteDespacho;
            p.MotivoCodigo = string.Empty;
            p.MensajeEstado = "Pedido confirmado y pendiente de despacho.";
        }, ct);
    }

    private async Task CancelarAsync(
        string pedidoId, GrupoProveedor[] grupos, string codigo, string motivo, CancellationToken ct)
    {
        await CambiarAsync(pedidoId, p =>
        {
            p.Estado = EstadoPedido.Cancelando;
            p.MotivoCodigo = codigo;
            p.MensajeEstado = motivo;
        }, ct);

        bool completa = true;
        for (int i = 0; i < grupos.Length; i++)
        {
            if ((grupos[i].Reservada || grupos[i].Incierta) && !grupos[i].Confirmada)
            {
                if (!await IntentarLiberarAsync(pedidoId, grupos[i].SedeId, ct)) completa = false;
            }
        }

        await CambiarAsync(pedidoId, p =>
        {
            if (completa)
            {
                p.Estado = EstadoPedido.Cancelado;
                p.MensajeEstado = motivo + " Se liberaron las reservas.";
            }
            else
            {
                p.Estado = EstadoPedido.RequiereRevision;
                p.MotivoCodigo = CodigosMotivo.LiberacionIncompleta;
                p.MensajeEstado = motivo + " Falló alguna liberación: requiere revisión.";
            }
        }, ct);
    }

    /// Al arrancar: lo que quedó RESERVANDO o CANCELANDO se cancela liberando todo (liberar un pedido sin reserva es
    /// inocuo y bloquea una reserva tardía); lo que quedó CONFIRMANDO reintenta la confirmación, que es idempotente.
    public async Task RecuperarAsync(CancellationToken ct = default)
    {
        Pedido[] copia = await ObtenerHistorialAsync(ct);
        for (int i = 0; i < copia.Length; i++)
        {
            EstadoPedido estado = copia[i].Estado;
            if (estado != EstadoPedido.Reservando && estado != EstadoPedido.Cancelando && estado != EstadoPedido.Confirmando) continue;

            GrupoProveedor[] grupos = Agrupar(copia[i]);
            for (int j = 0; j < grupos.Length; j++) grupos[j].Incierta = true;

            if (estado == EstadoPedido.Confirmando)
            {
                await ConfirmarGruposAsync(copia[i].PedidoId, grupos, ct);
            }
            else
            {
                await CancelarAsync(copia[i].PedidoId, grupos, CodigosMotivo.InterrumpidoAlReiniciar,
                    "El pedido se interrumpió al reiniciar el servicio.", ct);
            }
        }
    }

    private static bool Aceptado(ResultadoStock r, EstadoReserva esperado) =>
        r.Codigo == CodigosResultado.Ok && r.EstadoReserva == esperado;

    private static async Task<ResultadoStock?> IntentarAsync(Func<Task<ResultadoStock>> operacion)
    {
        try { return await operacion(); }
        catch (Exception) { return null; /* Sin respuesta válida: el llamador decide si el efecto es incierto. */ }
    }

    private async Task<bool> IntentarLiberarAsync(string pedidoId, string sede, CancellationToken ct)
    {
        ResultadoStock? r = await IntentarAsync(() => _stock.LiberarAsync(pedidoId, sede, ct));
        return r != null && Aceptado(r, EstadoReserva.Liberada);
    }

    // ───────────────────────────── Consultas ─────────────────────────────

    public async Task<Pedido[]> ObtenerHistorialAsync(CancellationToken ct = default)
    {
        await _datos.WaitAsync(ct);
        try { return OrdenarRecientesPrimero(CopiarTodosVivos(_pedidos)); }
        finally { _datos.Release(); }
    }

    /// Pedidos pendientes de despacho o ya en reparto.
    public async Task<Pedido[]> ObtenerPendientesAsync(CancellationToken ct = default)
    {
        await _datos.WaitAsync(ct);
        try
        {
            Pedido[] salida = Array.Empty<Pedido>();
            for (int i = 0; i < _pedidos.Length; i++)
            {
                if (_pedidos[i].Estado == EstadoPedido.PendienteDespacho || _pedidos[i].Estado == EstadoPedido.EnReparto)
                {
                    salida = Agregar(salida, Copiar(_pedidos[i]));
                }
            }
            return OrdenarRecientesPrimero(salida);
        }
        finally { _datos.Release(); }
    }

    public async Task<Pedido> ObtenerAsync(string pedidoId, CancellationToken ct = default)
    {
        await _datos.WaitAsync(ct);
        try
        {
            Pedido? p = Buscar(pedidoId);
            if (p == null) throw new ErrorPedidos(TipoError.NoEncontrado, "PEDIDO_DESCONOCIDO", "El pedido no existe en esta sede.");
            return Copiar(p);
        }
        finally { _datos.Release(); }
    }

    // ───────────────────────── Integración con Rutas y Ventas ─────────────────────────

    /// Rutas toma los pedidos pendientes creados hasta la hora de corte y los pasa a EN_REPARTO para ese recorrido.
    /// Repetir la llamada con el mismo recorrido devuelve los mismos pedidos.
    public async Task<CargaPedido[]> TomarPendientesAsync(string recorridoId, DateTimeOffset corteEn, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(recorridoId))
            throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS", "El recorrido es obligatorio.");

        await _datos.WaitAsync(ct);
        try
        {
            Pedido[] nuevo = CopiarTodosVivos(_pedidos);
            CargaPedido[] cargas = Array.Empty<CargaPedido>();
            bool cambio = false;
            for (int i = 0; i < nuevo.Length; i++)
            {
                Pedido p = nuevo[i];
                bool delRecorrido = p.Estado == EstadoPedido.EnReparto && p.RecorridoId == recorridoId;
                bool nuevoEnReparto = p.Estado == EstadoPedido.PendienteDespacho && p.FechaCreacion <= corteEn;
                if (!delRecorrido && !nuevoEnReparto) continue;
                if (nuevoEnReparto)
                {
                    p.Estado = EstadoPedido.EnReparto;
                    p.RecorridoId = recorridoId;
                    p.MensajeEstado = "En reparto en el recorrido " + recorridoId + ".";
                    cambio = true;
                }
                CargaPedido carga = new CargaPedido { PedidoId = p.PedidoId, DestinoId = p.DestinoId };
                CargaPedido[] mayor = new CargaPedido[cargas.Length + 1];
                Array.Copy(cargas, mayor, cargas.Length);
                mayor[mayor.Length - 1] = carga;
                cargas = mayor;
            }
            if (cambio)
            {
                await _repo.GuardarAsync(nuevo, ct);
                _pedidos = nuevo;
            }
            return cargas;
        }
        finally { _datos.Release(); }
    }

    /// Rutas confirma la entrega. Se guarda ENTREGADO y la intención de venta antes de responder; el envío a Ventas
    /// se intenta enseguida y, si falla, lo reintenta <see cref="ReintentarVentasPendientesAsync"/>.
    public async Task<Pedido> RegistrarEntregaAsync(EntregaRecibida entrega, CancellationToken ct = default)
    {
        if (entrega == null || string.IsNullOrWhiteSpace(entrega.PedidoId) || string.IsNullOrWhiteSpace(entrega.RecorridoId)
            || string.IsNullOrWhiteSpace(entrega.DestinoId) || entrega.MinutosTraslado < 0)
        {
            throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS",
                "La entrega requiere pedido, recorrido, destino y minutos de traslado no negativos.");
        }

        await CambiarAsync(entrega.PedidoId, p =>
        {
            if (p.Estado == EstadoPedido.Entregado)
            {
                if (p.RecorridoId != entrega.RecorridoId || p.DestinoId != entrega.DestinoId
                    || p.MinutosTraslado != entrega.MinutosTraslado || p.EntregadoEn != entrega.EntregadoEn)
                {
                    throw new ErrorPedidos(TipoError.Conflicto, "CLAVE_REUTILIZADA",
                        "El pedido ya se entregó con otros datos.");
                }
                return false;
            }
            if (p.Estado != EstadoPedido.EnReparto || p.RecorridoId != entrega.RecorridoId)
            {
                throw new ErrorPedidos(TipoError.Conflicto, "ESTADO_INCOMPATIBLE",
                    "El pedido no está en reparto en ese recorrido (estado " + TextoEstado.De(p.Estado) + ").");
            }
            if (p.DestinoId != entrega.DestinoId)
            {
                throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS",
                    "El destino de la entrega no coincide con el del pedido.");
            }
            p.Estado = EstadoPedido.Entregado;
            p.EntregadoEn = entrega.EntregadoEn;
            p.MinutosTraslado = entrega.MinutosTraslado;
            p.VentaEnviada = false;
            p.VentaRechazo = string.Empty;
            p.MotivoCodigo = string.Empty;
            p.MensajeEstado = "Pedido entregado.";
            return true;
        }, ct);

        await ReintentarVentaAsync(entrega.PedidoId, ct);
        return await ObtenerAsync(entrega.PedidoId, ct);
    }

    /// Reenvía a Ventas las entregas cuya venta aún no se confirmó. Es seguro repetirlo: Ventas es idempotente.
    public async Task<int> ReintentarVentasPendientesAsync(CancellationToken ct = default)
    {
        Pedido[] todos = await ObtenerHistorialAsync(ct);
        int enviadas = 0;
        for (int i = 0; i < todos.Length; i++)
        {
            if (todos[i].Estado == EstadoPedido.Entregado && !todos[i].VentaEnviada && todos[i].VentaRechazo.Length == 0)
            {
                if (await ReintentarVentaAsync(todos[i].PedidoId, ct)) enviadas++;
            }
        }
        return enviadas;
    }

    private async Task<bool> ReintentarVentaAsync(string pedidoId, CancellationToken ct)
    {
        Pedido pedido = await ObtenerAsync(pedidoId, ct);
        if (pedido.Estado != EstadoPedido.Entregado || pedido.VentaEnviada) return pedido.VentaEnviada;

        (ResultadoEnvioVenta resultado, string mensaje) = await _ventas.EnviarAsync(pedido, ct);
        if (resultado == ResultadoEnvioVenta.Reintentar) return false;

        await CambiarAsync(pedidoId, p =>
        {
            if (resultado == ResultadoEnvioVenta.Enviada) p.VentaEnviada = true;
            else p.VentaRechazo = mensaje;
            return true;
        }, ct);
        return resultado == ResultadoEnvioVenta.Enviada;
    }

    // ───────────────────────────── Auxiliares ─────────────────────────────

    private Task CambiarAsync(string pedidoId, Action<Pedido> cambio, CancellationToken ct) =>
        CambiarAsync(pedidoId, p => { cambio(p); return true; }, ct);

    /// Aplica el cambio al pedido vivo y guarda el archivo completo. Si guardar falla, la memoria no cambia.
    private async Task CambiarAsync(string pedidoId, Func<Pedido, bool> cambio, CancellationToken ct)
    {
        await _datos.WaitAsync(ct);
        try
        {
            Pedido? vivo = Buscar(pedidoId);
            if (vivo == null) throw new ErrorPedidos(TipoError.NoEncontrado, "PEDIDO_DESCONOCIDO", "El pedido no existe en esta sede.");

            // Se aplica sobre una copia del arreglo para poder descartar el cambio si guardar falla.
            Pedido[] nuevo = CopiarTodosVivos(_pedidos);
            Pedido objetivo = Localizar(nuevo, pedidoId)!;
            if (!cambio(objetivo)) return;
            await _repo.GuardarAsync(nuevo, ct);
            _pedidos = nuevo;
        }
        finally { _datos.Release(); }
    }

    private Pedido? Buscar(string pedidoId) => Localizar(_pedidos, pedidoId);

    private static Pedido? Localizar(Pedido[] arreglo, string pedidoId)
    {
        for (int i = 0; i < arreglo.Length; i++)
        {
            if (arreglo[i].PedidoId == pedidoId) return arreglo[i];
        }
        return null;
    }

    private static LineaPedido[] ConstruirLineas(LineaSolicitada[] solicitadas, ProductoCatalogo[] catalogo)
    {
        LineaPedido[] lineas = new LineaPedido[solicitadas.Length];
        for (int i = 0; i < solicitadas.Length; i++)
        {
            ProductoCatalogo? producto = null;
            for (int j = 0; j < catalogo.Length; j++)
            {
                if (catalogo[j].ProductoId == solicitadas[i].ProductoId) { producto = catalogo[j]; break; }
            }
            if (producto == null)
            {
                throw new ErrorPedidos(TipoError.DatosInvalidos, "PRODUCTO_DESCONOCIDO",
                    "El producto '" + solicitadas[i].ProductoId + "' no existe en el catálogo.");
            }
            lineas[i] = new LineaPedido
            {
                ProductoId = producto.ProductoId,
                Nombre = producto.Nombre,
                Cantidad = solicitadas[i].Cantidad,
                PrecioUnitarioCentimos = producto.PrecioUnitarioCentimos
            };
        }
        return lineas;
    }

    /// Reparte cada línea entre las sedes con disponibilidad: primero la propia y luego las demás en el orden del
    /// catálogo. Devuelve null si alguna línea no se puede completar con el disponible conocido.
    private AsignacionPedido[]? Asignar(LineaPedido[] lineas, ProductoCatalogo[] catalogo)
    {
        AsignacionPedido[] resultado = Array.Empty<AsignacionPedido>();
        for (int i = 0; i < lineas.Length; i++)
        {
            ProductoCatalogo? producto = null;
            for (int j = 0; j < catalogo.Length; j++)
            {
                if (catalogo[j].ProductoId == lineas[i].ProductoId) { producto = catalogo[j]; break; }
            }
            int faltante = lineas[i].Cantidad;
            for (int pasada = 0; pasada < 2 && faltante > 0; pasada++)
            {
                for (int k = 0; k < producto!.Ofertas.Length && faltante > 0; k++)
                {
                    OfertaCatalogo oferta = producto.Ofertas[k];
                    bool propia = oferta.SedeId == _sede;
                    if ((pasada == 0) != propia || oferta.Disponible <= 0) continue;
                    int tomar = Math.Min(faltante, oferta.Disponible);
                    AsignacionPedido[] mayor = new AsignacionPedido[resultado.Length + 1];
                    Array.Copy(resultado, mayor, resultado.Length);
                    mayor[mayor.Length - 1] = new AsignacionPedido { SedeId = oferta.SedeId, ProductoId = producto.ProductoId, Cantidad = tomar };
                    resultado = mayor;
                    faltante -= tomar;
                }
            }
            if (faltante > 0) return null;
        }
        return resultado;
    }

    private static GrupoProveedor[] Agrupar(Pedido pedido)
    {
        GrupoProveedor[] grupos = Array.Empty<GrupoProveedor>();
        for (int i = 0; i < pedido.Asignaciones.Length; i++)
        {
            AsignacionPedido a = pedido.Asignaciones[i];
            long precio = 0;
            for (int j = 0; j < pedido.Lineas.Length; j++)
            {
                if (pedido.Lineas[j].ProductoId == a.ProductoId) { precio = pedido.Lineas[j].PrecioUnitarioCentimos; break; }
            }

            int indice = -1;
            for (int j = 0; j < grupos.Length; j++)
            {
                if (grupos[j].SedeId == a.SedeId) { indice = j; break; }
            }
            if (indice < 0)
            {
                GrupoProveedor[] mayor = new GrupoProveedor[grupos.Length + 1];
                Array.Copy(grupos, mayor, grupos.Length);
                mayor[mayor.Length - 1] = new GrupoProveedor { SedeId = a.SedeId };
                grupos = mayor;
                indice = grupos.Length - 1;
            }
            LineaReserva[] lineas = new LineaReserva[grupos[indice].Lineas.Length + 1];
            Array.Copy(grupos[indice].Lineas, lineas, grupos[indice].Lineas.Length);
            lineas[lineas.Length - 1] = new LineaReserva(a.ProductoId, a.Cantidad, precio);
            grupos[indice].Lineas = lineas;
        }
        return grupos;
    }

    private static bool MismaSolicitud(Pedido existente, string destino, LineaSolicitada[] solicitadas)
    {
        if (existente.DestinoId != destino || existente.Lineas.Length != solicitadas.Length) return false;
        for (int i = 0; i < solicitadas.Length; i++)
        {
            bool igual = false;
            for (int j = 0; j < existente.Lineas.Length; j++)
            {
                if (existente.Lineas[j].ProductoId == solicitadas[i].ProductoId && existente.Lineas[j].Cantidad == solicitadas[i].Cantidad)
                {
                    igual = true;
                    break;
                }
            }
            if (!igual) return false;
        }
        return true;
    }

    private static void Validar(string solicitudId, string destino, LineaSolicitada[] lineas)
    {
        if (!Guid.TryParseExact(solicitudId ?? "", "D", out _))
            throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS", "La solicitudId debe ser un UUID.");
        if (string.IsNullOrWhiteSpace(destino))
            throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS", "Debe indicar el destino.");
        if (lineas == null || lineas.Length == 0)
            throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS", "El pedido debe tener al menos un producto.");
        for (int i = 0; i < lineas.Length; i++)
        {
            if (lineas[i] == null || string.IsNullOrWhiteSpace(lineas[i].ProductoId))
                throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS", "Cada línea debe indicar el producto.");
            if (lineas[i].Cantidad <= 0)
                throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS", "La cantidad debe ser un entero positivo.");
            for (int j = 0; j < i; j++)
            {
                if (lineas[j].ProductoId == lineas[i].ProductoId)
                    throw new ErrorPedidos(TipoError.DatosInvalidos, "DATOS_INVALIDOS", "Cada producto debe aparecer una sola vez.");
            }
        }
    }

    private static Pedido[] Agregar(Pedido[] arreglo, Pedido p)
    {
        Pedido[] nuevo = new Pedido[arreglo.Length + 1];
        Array.Copy(arreglo, nuevo, arreglo.Length);
        nuevo[nuevo.Length - 1] = p;
        return nuevo;
    }

    /// Inserción directa, sin librerías de ordenamiento: del más reciente al más antiguo.
    private static Pedido[] OrdenarRecientesPrimero(Pedido[] pedidos)
    {
        for (int i = 1; i < pedidos.Length; i++)
        {
            Pedido actual = pedidos[i];
            int j = i - 1;
            while (j >= 0 && pedidos[j].FechaCreacion < actual.FechaCreacion)
            {
                pedidos[j + 1] = pedidos[j];
                j--;
            }
            pedidos[j + 1] = actual;
        }
        return pedidos;
    }

    private static LineaPedido[] CopiarLineas(LineaPedido[] origen)
    {
        LineaPedido[] copia = new LineaPedido[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = new LineaPedido
            {
                ProductoId = origen[i].ProductoId,
                Nombre = origen[i].Nombre,
                Cantidad = origen[i].Cantidad,
                PrecioUnitarioCentimos = origen[i].PrecioUnitarioCentimos
            };
        }
        return copia;
    }

    private static AsignacionPedido[] CopiarAsignaciones(AsignacionPedido[] origen)
    {
        AsignacionPedido[] copia = new AsignacionPedido[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = new AsignacionPedido { SedeId = origen[i].SedeId, ProductoId = origen[i].ProductoId, Cantidad = origen[i].Cantidad };
        }
        return copia;
    }

    private static Pedido Copiar(Pedido o) => new Pedido
    {
        PedidoId = o.PedidoId,
        SolicitudId = o.SolicitudId,
        SedeOrigenId = o.SedeOrigenId,
        DestinoId = o.DestinoId,
        FechaCreacion = o.FechaCreacion,
        Estado = o.Estado,
        MotivoCodigo = o.MotivoCodigo,
        MensajeEstado = o.MensajeEstado,
        Lineas = CopiarLineas(o.Lineas),
        Asignaciones = CopiarAsignaciones(o.Asignaciones),
        RecorridoId = o.RecorridoId,
        EntregadoEn = o.EntregadoEn,
        MinutosTraslado = o.MinutosTraslado,
        VentaEnviada = o.VentaEnviada,
        VentaRechazo = o.VentaRechazo
    };

    private static Pedido[] CopiarTodosVivos(Pedido[] origen)
    {
        Pedido[] copia = new Pedido[origen.Length];
        for (int i = 0; i < origen.Length; i++) copia[i] = Copiar(origen[i]);
        return copia;
    }
}
