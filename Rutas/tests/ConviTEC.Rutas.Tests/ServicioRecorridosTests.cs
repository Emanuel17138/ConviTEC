using System;
using Xunit;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Grafo;
using ConviTEC.Rutas.Datos;
using ConviTEC.Rutas.Integracion;
using ConviTEC.Rutas.Recorridos;
using System.Collections.Generic;
using System.IO;

public class ServicioRecorridosTests
{
    private class PuertoPedidosSimulado : IPuertoPedidos
    {
        public Carga[] Cargas { get; set; } = new Carga[0];

        public string? RecorridoIdRecibido { get; private set; }
        public DateTimeOffset CorteRecibido { get; private set; }
        public int CantidadEntregasRegistradas { get; private set; }
        public bool RechazarEntrega { get; set; }
        public string EstadoEntregaRespuesta { get; set; } = "ENTREGADO";

        public Carga[] TomarPendientes(
            string recorridoId,
            DateTimeOffset corteEn)
        {
            RecorridoIdRecibido = recorridoId;
            CorteRecibido = corteEn;

            return Cargas;
        }

        public ResultadoEntrega RegistrarEntrega(Entrega entrega)
        {
            CantidadEntregasRegistradas++;

            if (RechazarEntrega)
            {
                throw new ExcepcionPedidos(
                    "ESTADO_INCOMPATIBLE",
                    "La entrega fue rechazada."
                );
            }

            return new ResultadoEntrega(
                entrega.PedidoId,
                EstadoEntregaRespuesta
            );
        }
    }
    private GrafoRutas CrearGrafo()
    {
        string ruta = System.IO.Path.Combine(
            AppContext.BaseDirectory,
            "Datos",
            "rutas.json"
        );

        DatosRutas datos = CargadorRutas.Cargar(ruta);

        return new GrafoRutas(datos);
    }

    private ServicioRecorridos CrearServicio(
        PuertoPedidosSimulado puerto,
        AlmacenRecorridos? almacen = null)
    {
        GrafoRutas grafo = CrearGrafo();

        Destino[] destinos =
        {
            new Destino("DEST_HEREDIA", "HER"),
            new Destino("DEST_CARTAGO", "CAR"),
            new Destino("DEST_LIBERIA", "LIB")
        };

        Sede[] sedes =
        {
            new Sede(
                "SEDE_SJ",
                "San José",
                "San José",
                "SJ"
            ),
            new Sede(
                "SEDE_ALA",
                "Alajuela",
                "Alajuela",
                "ALA"
            )
        };

        ConstructorRecorridos constructor =
            new ConstructorRecorridos(grafo, destinos);

        return new ServicioRecorridos(
            sedes,
            constructor,
            puerto,
            almacen
        );
    }

    [Fact]
    public void IniciarRecorrido_ConPedidos_DebeCrearRecorridoEnCurso()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_CARTAGO")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        Recorrido recorrido = servicio.IniciarRecorrido(
            "REC-001",
            "SEDE_SJ",
            corteEn
        );

        Assert.Equal("REC-001", recorrido.RecorridoId);
        Assert.Equal("SEDE_SJ", recorrido.SedeId);
        Assert.Equal("SJ", recorrido.OrigenId);
        Assert.Equal("SJ", recorrido.UbicacionActualId);

        Assert.Equal(EstadoRecorrido.EN_CURSO, recorrido.Estado);
        Assert.Null(recorrido.Motivo);
        Assert.Null(recorrido.MinutosTotales);

        Assert.Empty(recorrido.Paradas);

        Parada? siguiente = servicio.ObtenerSiguienteParada("REC-001");

        Assert.NotNull(siguiente);
        Assert.Equal("DEST_HEREDIA", siguiente.DestinoId);

        Assert.Equal("REC-001", puerto.RecorridoIdRecibido);
        Assert.Equal(corteEn, puerto.CorteRecibido);
    }

    [Fact]
    public void IniciarRecorrido_SinPedidos_DebeCrearRecorridoFinalizado()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[0];

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        Recorrido recorrido = servicio.IniciarRecorrido(
            "REC-002",
            "SEDE_SJ",
            corteEn
        );

        Assert.Equal("REC-002", recorrido.RecorridoId);
        Assert.Equal(EstadoRecorrido.FINALIZADO, recorrido.Estado);

        Assert.Empty(recorrido.Paradas);
        Assert.Equal(0, recorrido.MinutosTotales);
        Assert.Null(recorrido.Motivo);

        Assert.Equal("REC-002", puerto.RecorridoIdRecibido);
        Assert.Equal(corteEn, puerto.CorteRecibido);
    }

    [Fact]
    public void IniciarRecorrido_SedeInexistente_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        Assert.Throws<ArgumentException>(() =>
            servicio.IniciarRecorrido(
                "REC-003",
                "SEDE_INEXISTENTE",
                corteEn
            )
        );

        Assert.Null(puerto.RecorridoIdRecibido);
    }

    [Fact]
    public void IniciarRecorrido_IdentificadorVacio_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        Assert.Throws<ArgumentException>(() =>
            servicio.IniciarRecorrido(
                "",
                "SEDE_SJ",
                corteEn
            )
        );

        Assert.Null(puerto.RecorridoIdRecibido);
    }

    [Fact]
    public void IniciarRecorrido_CargasNulas_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = null!;

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        Assert.Throws<InvalidOperationException>(() =>
            servicio.IniciarRecorrido(
                "REC-004",
                "SEDE_SJ",
                corteEn
            )
        );

        Assert.Equal("REC-004", puerto.RecorridoIdRecibido);
    }

    [Fact]
    public void IniciarRecorrido_MismoIdYMismoCorte_DebeRetornarRecorridoExistente()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        Recorrido primero = servicio.IniciarRecorrido(
            "REC-005", "SEDE_SJ", corteEn);

        Recorrido segundo = servicio.IniciarRecorrido(
            "REC-005", "SEDE_SJ", corteEn);

        Assert.Same(primero, segundo);
    }

    [Fact]
    public void IniciarRecorrido_MismoIdYDiferenteCorte_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset primerCorte = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        DateTimeOffset segundoCorte = new DateTimeOffset(
            2026, 11, 30, 15, 0, 0, TimeSpan.FromHours(-6));

        servicio.IniciarRecorrido(
            "REC-006", "SEDE_SJ", primerCorte);

        ExcepcionPedidos excepcion = Assert.Throws<ExcepcionPedidos>(() =>
            servicio.IniciarRecorrido(
                "REC-006", "SEDE_SJ", segundoCorte)
        );

        Assert.Equal("CLAVE_REUTILIZADA", excepcion.Codigo);
    }

    [Fact]
    public void IniciarRecorrido_MismoIdYDiferenteSede_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        servicio.IniciarRecorrido(
            "REC-007",
            "SEDE_SJ",
            corteEn
        );

        ExcepcionPedidos excepcion = Assert.Throws<ExcepcionPedidos>(() =>
            servicio.IniciarRecorrido(
                "REC-007",
                "SEDE_ALA",
                corteEn
            )
        );

        Assert.Equal("CLAVE_REUTILIZADA", excepcion.Codigo);
    }

    [Fact]
    public void ObtenerSiguienteParada_DebeRetornarPrimeraParadaSinAvanzar()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_CARTAGO")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        servicio.IniciarRecorrido(
            "REC-007",
            "SEDE_SJ",
            corteEn
        );

        Parada primeraConsulta =
            servicio.ObtenerSiguienteParada("REC-007")!;

        Parada segundaConsulta =
            servicio.ObtenerSiguienteParada("REC-007")!;

        Assert.Equal("DEST_HEREDIA", primeraConsulta.DestinoId);
        Assert.Same(primeraConsulta, segundaConsulta);
    }

    [Fact]
    public void ObtenerSiguienteParada_RecorridoFinalizado_DebeRetornarNull()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[0];

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6));

        servicio.IniciarRecorrido(
            "REC-008",
            "SEDE_SJ",
            corteEn
        );

        Parada? siguiente =
            servicio.ObtenerSiguienteParada("REC-008");

        Assert.Null(siguiente);
    }

    [Fact]
    public void ObtenerSiguienteParada_RecorridoInexistente_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        ServicioRecorridos servicio = CrearServicio(puerto);

        Assert.Throws<KeyNotFoundException>(() =>
            servicio.ObtenerSiguienteParada("REC-INEXISTENTE")
        );
    }
    [Fact]
    public void RegistrarEntrega_ConEntregasPendientes_NoDebeAvanzarParada()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_HEREDIA"),
            new Carga("PED-003", "DEST_CARTAGO")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        servicio.IniciarRecorrido(
            "REC-001",
            "SEDE_SJ",
            new DateTimeOffset(2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6))
        );

        Parada? primera = servicio.ObtenerSiguienteParada("REC-001");

        Assert.NotNull(primera);
        Assert.Equal("DEST_HEREDIA", primera.DestinoId);

        servicio.RegistrarEntrega("REC-001", "PED-001");

        Parada? siguiente = servicio.ObtenerSiguienteParada("REC-001");

        Assert.NotNull(siguiente);

        Assert.Equal("DEST_HEREDIA", siguiente.DestinoId);
        Assert.Equal(2, siguiente.PedidoIds.Length);
    }

    [Fact]
    public void RegistrarEntrega_AlConfirmarTodosLosPedidos_DebeAvanzarParada()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_HEREDIA"),
            new Carga("PED-003", "DEST_CARTAGO")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        Recorrido recorrido = servicio.IniciarRecorrido(
            "REC-002",
            "SEDE_SJ",
            new DateTimeOffset(
                2026, 11, 30, 11, 0, 0,
                TimeSpan.FromHours(-6))
        );

        Parada? primera = servicio.ObtenerSiguienteParada("REC-002");

        Assert.NotNull(primera);
        Assert.Equal("DEST_HEREDIA", primera.DestinoId);

        servicio.RegistrarEntrega("REC-002", "PED-001");
        servicio.RegistrarEntrega("REC-002", "PED-002");

        Parada? siguiente = servicio.ObtenerSiguienteParada("REC-002");

        Assert.NotNull(siguiente);
        Assert.Equal("DEST_CARTAGO", siguiente.DestinoId);
        Assert.Single(siguiente.PedidoIds);
        Assert.Equal("PED-003", siguiente.PedidoIds[0]);
        Assert.Equal("HER", recorrido.UbicacionActualId);
    }

    [Fact]
    public void RegistrarEntrega_EnUltimaParada_DebeFinalizarRecorrido()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_HEREDIA"),
            new Carga("PED-003", "DEST_CARTAGO")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        Recorrido recorrido = servicio.IniciarRecorrido(
            "REC-003",
            "SEDE_SJ",
            new DateTimeOffset(
                2026, 11, 30, 11, 0, 0,
                TimeSpan.FromHours(-6))
        );

        Parada? primera = servicio.ObtenerSiguienteParada("REC-003");

        Assert.NotNull(primera);
        Assert.Equal("DEST_HEREDIA", primera.DestinoId);

        // Completar las entregas de Heredia.
        servicio.RegistrarEntrega("REC-003", "PED-001");
        servicio.RegistrarEntrega("REC-003", "PED-002");

        Parada? segunda = servicio.ObtenerSiguienteParada("REC-003");

        Assert.NotNull(segunda);
        Assert.Equal("DEST_CARTAGO", segunda.DestinoId);

        // Completar la entrega de Cartago.
        servicio.RegistrarEntrega("REC-003", "PED-003");

        Assert.Equal(EstadoRecorrido.FINALIZADO, recorrido.Estado);
        Assert.Equal(85, recorrido.MinutosTotales);
        Assert.Equal("CAR", recorrido.UbicacionActualId);
        Assert.Null(servicio.ObtenerSiguienteParada("REC-003"));
    }

    [Fact]
    public void RegistrarEntrega_DosVecesElMismoPedido_NoDebeNotificarDosVeces()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_HEREDIA")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        servicio.IniciarRecorrido(
            "REC-004",
            "SEDE_SJ",
            new DateTimeOffset(
                2026, 11, 30, 11, 0, 0,
                TimeSpan.FromHours(-6))
        );

        Parada? paradaInicial = servicio.ObtenerSiguienteParada("REC-004");

        Assert.NotNull(paradaInicial);
        Assert.Equal("DEST_HEREDIA", paradaInicial.DestinoId);

        // Primera confirmación.
        ResultadoEntrega primera = servicio.RegistrarEntrega(
            "REC-004",
            "PED-001"
        );

        // Repetición de la misma entrega.
        ResultadoEntrega segunda = servicio.RegistrarEntrega(
            "REC-004",
            "PED-001"
        );

        Assert.Equal("ENTREGADO", primera.Estado);
        Assert.Equal("ENTREGADO", segunda.Estado);

        // El módulo de pedidos solamente debe recibir una notificación.
        Assert.Equal(1, puerto.CantidadEntregasRegistradas);
    }

    [Fact]
    public void RegistrarEntrega_PedidoAjenoAlRecorrido_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        servicio.IniciarRecorrido(
            "REC-005",
            "SEDE_SJ",
            new DateTimeOffset(
                2026, 11, 30, 11, 0, 0,
                TimeSpan.FromHours(-6))
        );

        Parada? primera = servicio.ObtenerSiguienteParada("REC-005");

        Assert.NotNull(primera);
        Assert.Equal("DEST_HEREDIA", primera.DestinoId);

        Assert.Throws<ArgumentException>(() =>
            servicio.RegistrarEntrega("REC-005", "PED-999")
        );

        Assert.Equal(0, puerto.CantidadEntregasRegistradas);
    }

    [Fact]
    public void RegistrarEntrega_SiPedidosRechazaEntrega_NoDebeAvanzarParada()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_CARTAGO")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corte = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
        );

        servicio.IniciarRecorrido("REC-001", "SEDE_SJ", corte);

        Parada? primera = servicio.ObtenerSiguienteParada("REC-001");

        Assert.NotNull(primera);
        Assert.Equal("DEST_HEREDIA", primera.DestinoId);

        puerto.RechazarEntrega = true;

        Assert.Throws<ExcepcionPedidos>(() =>
            servicio.RegistrarEntrega("REC-001", "PED-001")
        );

        Parada? siguiente = servicio.ObtenerSiguienteParada("REC-001");

        Assert.NotNull(siguiente);
        Assert.Equal("DEST_HEREDIA", siguiente.DestinoId);
        Assert.Equal(1, puerto.CantidadEntregasRegistradas);
    }

    [Fact]
    public void RegistrarEntrega_RespuestaIncorrecta_NoDebeAvanzarParada()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA"),
            new Carga("PED-002", "DEST_CARTAGO")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corte = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
        );

        servicio.IniciarRecorrido("REC-001", "SEDE_SJ", corte);

        Parada? primera = servicio.ObtenerSiguienteParada("REC-001");

        Assert.NotNull(primera);
        Assert.Equal("DEST_HEREDIA", primera.DestinoId);

        puerto.EstadoEntregaRespuesta = "PENDIENTE";

        Assert.Throws<InvalidOperationException>(() =>
            servicio.RegistrarEntrega("REC-001", "PED-001")
        );

        Parada? siguiente = servicio.ObtenerSiguienteParada("REC-001");

        Assert.NotNull(siguiente);
        Assert.Equal("DEST_HEREDIA", siguiente.DestinoId);
        Assert.Equal(1, puerto.CantidadEntregasRegistradas);
    }

    [Fact]
    public void ObtenerSiguienteParada_RecorridoBloqueado_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corte = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
        );

        Recorrido recorrido = servicio.IniciarRecorrido(
            "REC-001", "SEDE_SJ", corte
        );

        recorrido.Estado = EstadoRecorrido.BLOQUEADO;
        recorrido.Motivo = new MotivoRecorrido(
            "ERROR_PEDIDOS",
            "No fue posible completar la entrega."
        );

        InvalidOperationException excepcion =
            Assert.Throws<InvalidOperationException>(() =>
                servicio.ObtenerSiguienteParada("REC-001")
            );

        Assert.Equal(
            "No fue posible completar la entrega.",
            excepcion.Message
        );
    }

    [Fact]
    public void ObtenerRecorridos_DebeRetornarTodosLosRecorridos()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corte = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
        );

        servicio.IniciarRecorrido("REC-001", "SEDE_SJ", corte);
        servicio.IniciarRecorrido("REC-002", "SEDE_SJ", corte.AddHours(4));

        Recorrido[] resultado = servicio.ObtenerRecorridos();

        Assert.Equal(2, resultado.Length);
        Assert.Equal("REC-001", resultado[0].RecorridoId);
        Assert.Equal("REC-002", resultado[1].RecorridoId);
    }

    [Fact]
    public void ObtenerRecorrido_Existente_DebeRetornarRecorrido()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corte = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
        );

        servicio.IniciarRecorrido("REC-001", "SEDE_SJ", corte);

        Recorrido resultado = servicio.ObtenerRecorrido("REC-001");

        Assert.Equal("REC-001", resultado.RecorridoId);
    }

    [Fact]
    public void ObtenerRecorrido_Inexistente_DebeLanzarExcepcion()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        ServicioRecorridos servicio = CrearServicio(puerto);

        Assert.Throws<KeyNotFoundException>(() =>
            servicio.ObtenerRecorrido("REC-999")
        );
    }

    [Fact]
    public void ReiniciarServicio_DebeRecuperarRecorridoYProgreso()
    {
        string directorio = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString()
        );

        string ruta = Path.Combine(directorio, "recorridos.json");

        try
        {
            AlmacenRecorridos almacen = new AlmacenRecorridos(ruta);

            PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

            puerto.Cargas = new Carga[]
            {
                new Carga("PED-001", "DEST_HEREDIA"),
                new Carga("PED-002", "DEST_HEREDIA"),
                new Carga("PED-003", "DEST_CARTAGO")
            };

            DateTimeOffset corte = new DateTimeOffset(
                2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
            );

            ServicioRecorridos primerServicio =
                CrearServicio(puerto, almacen);

            primerServicio.IniciarRecorrido(
                "REC-001",
                "SEDE_SJ",
                corte
            );

            Parada? primera = primerServicio.ObtenerSiguienteParada("REC-001");

            Assert.NotNull(primera);
            Assert.Equal("DEST_HEREDIA", primera.DestinoId);

            primerServicio.RegistrarEntrega(
                "REC-001",
                "PED-001"
            );

            ServicioRecorridos segundoServicio =
                CrearServicio(puerto, almacen);

            Recorrido recuperado =
                segundoServicio.ObtenerRecorrido("REC-001");

            Assert.Equal(
                EstadoRecorrido.EN_CURSO,
                recuperado.Estado
            );

            Assert.Equal("SJ", recuperado.UbicacionActualId);

            Assert.Equal(
                "DEST_HEREDIA",
                segundoServicio.ObtenerSiguienteParada("REC-001")!.DestinoId
            );

            ResultadoEntrega resultado =
                segundoServicio.RegistrarEntrega(
                    "REC-001",
                    "PED-001"
                );

            Assert.Equal("ENTREGADO", resultado.Estado);
            Assert.Equal(1, puerto.CantidadEntregasRegistradas);

            segundoServicio.RegistrarEntrega(
                "REC-001",
                "PED-002"
            );

            Assert.Equal(2, puerto.CantidadEntregasRegistradas);

            Assert.Equal(
                "DEST_CARTAGO",
                segundoServicio.ObtenerSiguienteParada("REC-001")!.DestinoId
            );

            Assert.Equal("SJ", recuperado.UbicacionActualId);
        }
        finally
        {
            if (Directory.Exists(directorio))
            {
                Directory.Delete(directorio, true);
            }
        }
    }

    [Fact]
    public void ReiniciarServicio_TodasLasEntregasConfirmadas_DebeCompletarParada()
    {
        string directorio = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString()
        );

        string ruta = Path.Combine(directorio, "recorridos.json");

        try
        {
            AlmacenRecorridos almacen = new AlmacenRecorridos(ruta);

            DateTimeOffset corte = new DateTimeOffset(
                2026, 11, 30, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Recorrido recorrido = new Recorrido(
                "REC-RECUPERACION",
                "SEDE_SJ",
                corte,
                "SJ",
                "SJ",
                EstadoRecorrido.EN_CURSO,
                null,
                new Parada[0],
                null
            );

            Parada paradaEnProceso = new Parada(
                "DEST_HEREDIA",
                new string[] { "SJ", "HER" },
                new string[] { "PED-001", "PED-002" },
                20,
                20,
                corte.AddMinutes(20)
            );

            EstadoPersistenciaRecorridos estado =
                new EstadoPersistenciaRecorridos();

            estado.Recorridos = new Recorrido[] { recorrido };

            estado.CargasPendientes = new Carga[][]
            {
                new Carga[]
                {
                    new Carga("PED-001", "DEST_HEREDIA"),
                    new Carga("PED-002", "DEST_HEREDIA"),
                    new Carga("PED-003", "DEST_CARTAGO")
                }
            };

            estado.ParadasEnProceso = new Parada?[]
            {
                paradaEnProceso
            };

            estado.MinutosAcumulados = new int[] { 0 };

            estado.ConfirmacionesEnProceso = new bool[][]
            {
                new bool[] { true, true }
            };

            estado.CargasObtenidas = new bool[] { true };

            almacen.Guardar(estado);

            PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

            ServicioRecorridos servicio =
                CrearServicio(puerto, almacen);

            Recorrido recuperado =
                servicio.ObtenerRecorrido("REC-RECUPERACION");

            Assert.Single(recuperado.Paradas);
            Assert.Equal("DEST_HEREDIA", recuperado.Paradas[0].DestinoId);
            Assert.Equal("HER", recuperado.UbicacionActualId);
            Assert.Equal(20, recuperado.Paradas[0].MinutosAcumulados);

            Parada? siguiente =
                servicio.ObtenerSiguienteParada("REC-RECUPERACION");

            Assert.NotNull(siguiente);
            Assert.Equal("DEST_CARTAGO", siguiente.DestinoId);
        }
        finally
        {
            if (Directory.Exists(directorio))
            {
                Directory.Delete(directorio, true);
            }
        }
    }

    [Fact]
    public void CrearServicio_EstadoPersistidoConArreglosIncompatibles_DebeLanzarExcepcion()
    {
        string directorio = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString()
        );

        string rutaArchivo = Path.Combine(
            directorio,
            "recorridos.json"
        );

        try
        {
            AlmacenRecorridos almacen = new AlmacenRecorridos(rutaArchivo);

            EstadoPersistenciaRecorridos estado =
                new EstadoPersistenciaRecorridos();

            // Existe un estado de carga, pero no existe el recorrido correspondiente.
            estado.CargasObtenidas = new bool[] { true };

            almacen.Guardar(estado);

            PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

            Assert.Throws<InvalidOperationException>(
                () => CrearServicio(puerto, almacen)
            );
        }
        finally
        {
            if (Directory.Exists(directorio))
            {
                Directory.Delete(directorio, true);
            }
        }
    }

    [Fact]
    public void CrearServicio_RecorridosConIdentificadoresDuplicados_DebeLanzarExcepcion()
    {
        string directorio = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString()
        );

        string rutaArchivo = Path.Combine(
            directorio,
            "recorridos.json"
        );

        try
        {
            AlmacenRecorridos almacen = new AlmacenRecorridos(rutaArchivo);

            DateTimeOffset corte = new DateTimeOffset(
                2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
            );

            Recorrido[] recorridos = new Recorrido[]
            {
                new Recorrido(
                    "REC-001", "SEDE_SJ", corte,
                    "SJ", "SJ", EstadoRecorrido.FINALIZADO,
                    null, new Parada[0], 0
                ),
                new Recorrido(
                    "REC-001", "SEDE_SJ", corte,
                    "SJ", "SJ", EstadoRecorrido.FINALIZADO,
                    null, new Parada[0], 0
                )
            };

            EstadoPersistenciaRecorridos estado =
                new EstadoPersistenciaRecorridos();

            estado.Recorridos = recorridos;

            estado.CargasPendientes = new Carga[][]
            {
                new Carga[0],
                new Carga[0]
            };

            estado.ParadasEnProceso = new Parada?[]
            {
                null,
                null
            };

            estado.MinutosAcumulados = new int[] { 0, 0 };

            estado.ConfirmacionesEnProceso = new bool[][]
            {
                new bool[0],
                new bool[0]
            };

            estado.CargasObtenidas = new bool[] { true, true };

            almacen.Guardar(estado);

            PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

            Assert.Throws<InvalidOperationException>(
                () => CrearServicio(puerto, almacen)
            );
        }
        finally
        {
            if (Directory.Exists(directorio))
            {
                Directory.Delete(directorio, true);
            }
        }
    }
    [Fact]
    public void ObtenerRecorrido_ModificarCopia_NoDebeModificarEstadoInterno()
    {
        PuertoPedidosSimulado puerto = new PuertoPedidosSimulado();

        puerto.Cargas = new Carga[]
        {
            new Carga("PED-001", "DEST_HEREDIA")
        };

        ServicioRecorridos servicio = CrearServicio(puerto);

        DateTimeOffset corteEn = new DateTimeOffset(
            2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
        );

        servicio.IniciarRecorrido(
            "REC-COPIA",
            "SEDE_SJ",
            corteEn
        );

        Recorrido copia = servicio.ObtenerRecorrido("REC-COPIA");

        copia.UbicacionActualId = "LIB";
        copia.Estado = EstadoRecorrido.FINALIZADO;

        Recorrido original = servicio.ObtenerRecorrido("REC-COPIA");

        Assert.Equal("SJ", original.UbicacionActualId);
        Assert.Equal(EstadoRecorrido.EN_CURSO, original.Estado);
    }
}