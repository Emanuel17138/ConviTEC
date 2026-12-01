using System;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Integracion;
using System.Collections.Generic;
using ConviTEC.Rutas.Datos;

namespace ConviTEC.Rutas.Recorridos
{
    public class ServicioRecorridos
    {
        private readonly Sede[] sedes;
        private readonly ConstructorRecorridos constructor;
        private readonly IPuertoPedidos puertoPedidos;
        private Recorrido[] recorridos;
        private Carga[][] cargasPendientes;
        private Parada?[] paradasEnProceso;
        private int[] minutosAcumulados;
        private bool[][] confirmacionesEnProceso;
        private bool[] cargasObtenidas;
        private readonly AlmacenRecorridos? almacen;

        public ServicioRecorridos(
            Sede[] sedes,
            ConstructorRecorridos constructor,
            IPuertoPedidos puertoPedidos,
            AlmacenRecorridos? almacen = null)
        {
            if (sedes == null)
            {
                throw new ArgumentNullException(nameof(sedes));
            }

            if (constructor == null)
            {
                throw new ArgumentNullException(nameof(constructor));
            }

            if (puertoPedidos == null)
            {
                throw new ArgumentNullException(nameof(puertoPedidos));
            }

            this.sedes = new Sede[sedes.Length];

            for (int i = 0; i < sedes.Length; i++)
            {
                if (sedes[i] == null)
                {
                    throw new ArgumentException(
                        "La lista de sedes contiene un elemento nulo.");
                }

                this.sedes[i] = new Sede(
                    sedes[i].SedeId,
                    sedes[i].Nombre,
                    sedes[i].Ubicacion,
                    sedes[i].NodoId
                );
            }

            ValidarSedes();

            this.constructor = constructor;
            this.puertoPedidos = puertoPedidos;
            this.almacen = almacen;

            recorridos = new Recorrido[0];
            cargasPendientes = new Carga[0][];
            paradasEnProceso = new Parada?[0];
            minutosAcumulados = new int[0];
            confirmacionesEnProceso = new bool[0][];
            cargasObtenidas = new bool[0];

            if (this.almacen != null)
            {
                EstadoPersistenciaRecorridos estado = this.almacen.Cargar();

                ValidarEstadoPersistido(estado);

                recorridos = estado.Recorridos;
                cargasPendientes = estado.CargasPendientes;
                paradasEnProceso = estado.ParadasEnProceso;
                minutosAcumulados = estado.MinutosAcumulados;
                confirmacionesEnProceso = estado.ConfirmacionesEnProceso;
                cargasObtenidas = estado.CargasObtenidas;
            }

            RecuperarParadasConfirmadas();
        }

        private Sede BuscarSede(string sedeId)
        {
            if (string.IsNullOrWhiteSpace(sedeId))
            {
                throw new ArgumentException(
                    "El identificador de la sede no puede estar vacío.");
            }

            for (int i = 0; i < sedes.Length; i++)
            {
                if (string.Equals(
                    sedes[i].SedeId,
                    sedeId,
                    StringComparison.Ordinal))
                {
                    return sedes[i];
                }
            }

            throw new ArgumentException(
                "No existe una sede con el identificador indicado.");
        }

        private void AgregarRecorrido(Recorrido recorrido)
        {
            Recorrido[] nuevosRecorridos =
                new Recorrido[recorridos.Length + 1];

            Carga[][] nuevasCargas =
                new Carga[cargasPendientes.Length + 1][];

            Parada?[] nuevasParadas =
                new Parada?[paradasEnProceso.Length + 1];

            int[] nuevosMinutos =
                new int[minutosAcumulados.Length + 1];

            bool[][] nuevasConfirmaciones =
                new bool[confirmacionesEnProceso.Length + 1][];

            bool[] nuevasCargasObtenidas =
                new bool[cargasObtenidas.Length + 1];

            for (int i = 0; i < recorridos.Length; i++)
            {
                nuevosRecorridos[i] = recorridos[i];
                nuevasCargas[i] = cargasPendientes[i];
                nuevasParadas[i] = paradasEnProceso[i];
                nuevosMinutos[i] = minutosAcumulados[i];
                nuevasConfirmaciones[i] = confirmacionesEnProceso[i];
                nuevasCargasObtenidas[i] = cargasObtenidas[i];
            }

            int nuevoIndice = recorridos.Length;

            nuevosRecorridos[nuevoIndice] = recorrido;
            nuevasCargas[nuevoIndice] = new Carga[0];
            nuevasParadas[nuevoIndice] = null;
            nuevosMinutos[nuevoIndice] = 0;
            nuevasConfirmaciones[nuevoIndice] = new bool[0];
            nuevasCargasObtenidas[nuevoIndice] = false;

            recorridos = nuevosRecorridos;
            cargasPendientes = nuevasCargas;
            paradasEnProceso = nuevasParadas;
            minutosAcumulados = nuevosMinutos;
            confirmacionesEnProceso = nuevasConfirmaciones;
            cargasObtenidas = nuevasCargasObtenidas;

            GuardarEstado();
        }
        
        private void GuardarEstado()
        {
            if (almacen == null)
            {
                return;
            }

            EstadoPersistenciaRecorridos estado =
                new EstadoPersistenciaRecorridos();

            estado.Recorridos = recorridos;
            estado.CargasPendientes = cargasPendientes;
            estado.ParadasEnProceso = paradasEnProceso;
            estado.MinutosAcumulados = minutosAcumulados;
            estado.ConfirmacionesEnProceso = confirmacionesEnProceso;
            estado.CargasObtenidas = cargasObtenidas;

            almacen.Guardar(estado);
        }

        private int BuscarIndiceRecorrido(string recorridoId)
        {
            for (int i = 0; i < recorridos.Length; i++)
            {
                if (string.Equals(
                    recorridos[i].RecorridoId,
                    recorridoId,
                    StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private int BuscarIndicePedido(Parada parada, string pedidoId)
        {
            for (int i = 0; i < parada.PedidoIds.Length; i++)
            {
                if (string.Equals(
                    parada.PedidoIds[i],
                    pedidoId,
                    StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private void RecuperarParadasConfirmadas()
        {
            for (int i = 0; i < paradasEnProceso.Length; i++)
            {
                Parada? parada = paradasEnProceso[i];

                if (parada == null)
                {
                    continue;
                }

                bool todasConfirmadas = true;

                for (int j = 0; j < confirmacionesEnProceso[i].Length; j++)
                {
                    if (!confirmacionesEnProceso[i][j])
                    {
                        todasConfirmadas = false;
                        break;
                    }
                }

                if (todasConfirmadas)
                {
                    CompletarParada(i, parada);
                }
            }
        }

        public Parada? ObtenerSiguienteParada(string recorridoId)
        {
            if (string.IsNullOrWhiteSpace(recorridoId))
            {
                throw new ArgumentException(
                    "El identificador del recorrido no puede estar vacío.");
            }

            int indice = BuscarIndiceRecorrido(recorridoId);

            if (indice < 0)
            {
                throw new KeyNotFoundException(
                    "No existe un recorrido con el identificador indicado.");
            }

            Recorrido recorrido = recorridos[indice];

            if (recorrido.Estado == EstadoRecorrido.BLOQUEADO)
            {
                string mensaje = recorrido.Motivo == null
                    ? "El recorrido está bloqueado."
                    : recorrido.Motivo.Mensaje;

                throw new InvalidOperationException(mensaje);
            }

            if (recorrido.Estado == EstadoRecorrido.FINALIZADO)
            {
                return null;
            }

            if (!cargasObtenidas[indice])
            {
                throw new InvalidOperationException(
                    "Las cargas del recorrido todavía no han sido obtenidas."
                );
            }

            if (paradasEnProceso[indice] != null)
            {
                return paradasEnProceso[indice];
            }

            if (cargasPendientes[indice].Length == 0)
            {
                recorrido.Estado = EstadoRecorrido.FINALIZADO;
                recorrido.MinutosTotales = minutosAcumulados[indice];

                GuardarEstado();
                return null;
            }

            try
            {
                Parada parada = constructor.ConstruirSiguienteParada(
                    recorrido.UbicacionActualId,
                    cargasPendientes[indice],
                    minutosAcumulados[indice],
                    recorrido.CorteEn
                );

                paradasEnProceso[indice] = parada;
                confirmacionesEnProceso[indice] =
                    new bool[parada.PedidoIds.Length];

                GuardarEstado();

                return parada;
            }
            catch (InvalidOperationException excepcion)
            {
                recorrido.Estado = EstadoRecorrido.BLOQUEADO;
                recorrido.Motivo = new MotivoRecorrido(
                    "DESTINO_INALCANZABLE",
                    excepcion.Message
                );

                GuardarEstado();

                throw;
            }
        }

        private Recorrido CopiarRecorrido(Recorrido original)
        {
            MotivoRecorrido? motivo = null;

            if (original.Motivo != null)
            {
                motivo = new MotivoRecorrido(
                    original.Motivo.Codigo,
                    original.Motivo.Mensaje
                );
            }

            Parada[] paradas = new Parada[original.Paradas.Length];

            for (int i = 0; i < original.Paradas.Length; i++)
            {
                Parada paradaOriginal = original.Paradas[i];

                string[] camino = new string[paradaOriginal.Camino.Length];

                for (int j = 0; j < camino.Length; j++)
                {
                    camino[j] = paradaOriginal.Camino[j];
                }

                string[] pedidoIds = new string[paradaOriginal.PedidoIds.Length];

                for (int j = 0; j < pedidoIds.Length; j++)
                {
                    pedidoIds[j] = paradaOriginal.PedidoIds[j];
                }

                paradas[i] = new Parada(
                    paradaOriginal.DestinoId,
                    camino,
                    pedidoIds,
                    paradaOriginal.MinutosTramo,
                    paradaOriginal.MinutosAcumulados,
                    paradaOriginal.LlegadaEn
                );
            }

            return new Recorrido(
                original.RecorridoId,
                original.SedeId,
                original.CorteEn,
                original.OrigenId,
                original.UbicacionActualId,
                original.Estado,
                motivo,
                paradas,
                original.MinutosTotales
            );
        }

        public Recorrido[] ObtenerRecorridos()
        {
            Recorrido[] resultado = new Recorrido[recorridos.Length];

            for (int i = 0; i < recorridos.Length; i++)
            {
                resultado[i] = CopiarRecorrido(recorridos[i]);
            }

            return resultado;
        }

        public Recorrido ObtenerRecorrido(string recorridoId)
        {
            if (string.IsNullOrWhiteSpace(recorridoId))
            {
                throw new ArgumentException(
                    "El identificador del recorrido no puede estar vacío.");
            }

            int indice = BuscarIndiceRecorrido(recorridoId);

            if (indice < 0)
            {
                throw new KeyNotFoundException(
                    "No existe un recorrido con el identificador indicado.");
            }

            return CopiarRecorrido(recorridos[indice]);
        }

        public ResultadoEntrega RegistrarEntrega(
            string recorridoId,
            string pedidoId)
        {
            return RegistrarEntrega(
                recorridoId,
                pedidoId,
                DateTimeOffset.Now
            );
        }

        public ResultadoEntrega RegistrarEntrega(
            string recorridoId,
            string pedidoId,
            DateTimeOffset ahora)
        {
            if (string.IsNullOrWhiteSpace(recorridoId))
            {
                throw new ArgumentException(
                    "El identificador del recorrido es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(pedidoId))
            {
                throw new ArgumentException(
                    "El identificador del pedido es obligatorio.");
            }

            int indiceRecorrido = BuscarIndiceRecorrido(recorridoId);

            if (indiceRecorrido < 0)
            {
                throw new KeyNotFoundException(
                    "El recorrido no existe.");
            }

            Recorrido recorrido = recorridos[indiceRecorrido];

            // Comprobar si el pedido ya pertenece a una parada completada.
            for (int i = 0; i < recorrido.Paradas.Length; i++)
            {
                int indiceCompletado = BuscarIndicePedido(
                    recorrido.Paradas[i],
                    pedidoId
                );

                if (indiceCompletado >= 0)
                {
                    return new ResultadoEntrega(pedidoId, "ENTREGADO");
                }
            }

            if (recorrido.Estado == EstadoRecorrido.BLOQUEADO)
            {
                throw new InvalidOperationException(
                    recorrido.Motivo?.Mensaje ?? "El recorrido está bloqueado.");
            }

            if (recorrido.Estado == EstadoRecorrido.FINALIZADO)
            {
                throw new InvalidOperationException(
                    "El recorrido ya está finalizado.");
            }

            Parada? parada = paradasEnProceso[indiceRecorrido];

            if (parada == null)
            {
                throw new InvalidOperationException(
                    "No existe una parada en proceso para este recorrido.");
            }

            int indicePedido = BuscarIndicePedido(parada, pedidoId);

            if (indicePedido < 0)
            {
                throw new ArgumentException(
                    "El pedido no pertenece a la parada actual.");
            }

            if (confirmacionesEnProceso[indiceRecorrido][indicePedido])
            {
                return new ResultadoEntrega(pedidoId, "ENTREGADO");
            }

            if (ahora < parada.LlegadaEn)
            {
                throw new InvalidOperationException(
                    "Todavía no se ha alcanzado la hora de llegada de la parada.");
            }

            Entrega entrega = new Entrega(
                pedidoId,
                recorridoId,
                parada.DestinoId,
                parada.LlegadaEn,
                parada.MinutosAcumulados
            );

            ResultadoEntrega resultado =
                puertoPedidos.RegistrarEntrega(entrega);

            if (resultado == null ||
                resultado.PedidoId != pedidoId ||
                resultado.Estado != "ENTREGADO")
            {
                throw new InvalidOperationException(
                    "El módulo de pedidos no confirmó correctamente la entrega.");
            }

            // Persistir inmediatamente la confirmación individual.
            confirmacionesEnProceso[indiceRecorrido][indicePedido] = true;

            GuardarEstado();

            bool todasConfirmadas = true;

            for (int i = 0;
                i < confirmacionesEnProceso[indiceRecorrido].Length;
                i++)
            {
                if (!confirmacionesEnProceso[indiceRecorrido][i])
                {
                    todasConfirmadas = false;
                    break;
                }
            }

            if (!todasConfirmadas)
            {
                return resultado;
            }

            // Incorporar la parada a las paradas completadas.
            CompletarParada(indiceRecorrido, parada);

            return resultado; 
        }

        private void CompletarParada(
            int indiceRecorrido,
            Parada parada)
        {
            Recorrido recorrido = recorridos[indiceRecorrido];

            Parada[] paradasCompletadas =
                new Parada[recorrido.Paradas.Length + 1];

            for (int i = 0; i < recorrido.Paradas.Length; i++)
            {
                paradasCompletadas[i] = recorrido.Paradas[i];
            }

            paradasCompletadas[paradasCompletadas.Length - 1] = parada;
            recorrido.Paradas = paradasCompletadas;

            recorrido.UbicacionActualId =
                parada.Camino[parada.Camino.Length - 1];

            minutosAcumulados[indiceRecorrido] =
                parada.MinutosAcumulados;

            Carga[] cargas = cargasPendientes[indiceRecorrido];

            int cantidadRestante = cargas.Length - parada.PedidoIds.Length;
            Carga[] restantes = new Carga[cantidadRestante];

            int indiceRestante = 0;

            for (int i = 0; i < cargas.Length; i++)
            {
                bool perteneceAParada = false;

                for (int j = 0; j < parada.PedidoIds.Length; j++)
                {
                    if (cargas[i].PedidoId == parada.PedidoIds[j])
                    {
                        perteneceAParada = true;
                        break;
                    }
                }

                if (!perteneceAParada)
                {
                    restantes[indiceRestante] = cargas[i];
                    indiceRestante++;
                }
            }

            cargasPendientes[indiceRecorrido] = restantes;
            paradasEnProceso[indiceRecorrido] = null;
            confirmacionesEnProceso[indiceRecorrido] = new bool[0];

            if (restantes.Length == 0)
            {
                recorrido.Estado = EstadoRecorrido.FINALIZADO;
                recorrido.MinutosTotales = minutosAcumulados[indiceRecorrido];
            }

            GuardarEstado();
        }

        private void ValidarSedes()
        {
            for (int i = 0; i < sedes.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(sedes[i].SedeId))
                {
                    throw new ArgumentException(
                        "Una sede tiene un identificador vacío.");
                }

                if (string.IsNullOrWhiteSpace(sedes[i].NodoId))
                {
                    throw new ArgumentException(
                        "Una sede tiene un nodo de origen vacío.");
                }

                for (int j = i + 1; j < sedes.Length; j++)
                {
                    if (string.Equals(
                        sedes[i].SedeId,
                        sedes[j].SedeId,
                        StringComparison.Ordinal))
                    {
                        throw new ArgumentException(
                            "Existen identificadores de sede duplicados.");
                    }
                }
            }
        }

        public Recorrido IniciarRecorrido(
            string recorridoId,
            string sedeId,
            DateTimeOffset corteEn)
        {
            if (string.IsNullOrWhiteSpace(recorridoId))
            {
                throw new ArgumentException(
                    "El identificador del recorrido no puede estar vacío.");
            }

            int indiceExistente = BuscarIndiceRecorrido(recorridoId);

            if (indiceExistente >= 0)
            {
                Recorrido existente = recorridos[indiceExistente];

                if (existente.SedeId != sedeId)
                {
                    throw new ExcepcionPedidos(
                        "CLAVE_REUTILIZADA",
                        "El identificador del recorrido ya fue utilizado con otra sede."
                    );
                }

                if (existente.CorteEn != corteEn)
                {
                    throw new ExcepcionPedidos(
                        "CLAVE_REUTILIZADA",
                        "El identificador del recorrido ya fue utilizado con otra hora de corte."
                    );
                }

                if (cargasObtenidas[indiceExistente])
                {
                    return existente;
                }

                return ObtenerCargasRecorrido(indiceExistente);
            }

            Sede sede = BuscarSede(sedeId);

            Recorrido recorrido = new Recorrido(
                recorridoId,
                sede.SedeId,
                corteEn,
                sede.NodoId,
                sede.NodoId,
                EstadoRecorrido.EN_CURSO,
                null,
                new Parada[0],
                null
            );

            AgregarRecorrido(recorrido);

            int nuevoIndice = BuscarIndiceRecorrido(recorridoId);

            return ObtenerCargasRecorrido(nuevoIndice);
        }

        private Recorrido ObtenerCargasRecorrido(int indiceRecorrido)
        {
            Recorrido recorrido = recorridos[indiceRecorrido];

            Carga[] cargas = puertoPedidos.TomarPendientes(
                recorrido.RecorridoId,
                recorrido.CorteEn
            );

            if (cargas == null)
            {
                throw new InvalidOperationException(
                    "El módulo de pedidos devolvió una carga nula."
                );
            }

            Carga[] copiaCargas = new Carga[cargas.Length];

            for (int i = 0; i < cargas.Length; i++)
            {
                if (cargas[i] == null ||
                    string.IsNullOrWhiteSpace(cargas[i].PedidoId) ||
                    string.IsNullOrWhiteSpace(cargas[i].DestinoId))
                {
                    throw new InvalidOperationException(
                        "El módulo de pedidos devolvió una carga inválida."
                    );
                }

                for (int j = 0; j < i; j++)
                {
                    if (string.Equals(
                        cargas[i].PedidoId,
                        cargas[j].PedidoId,
                        StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            "El módulo de pedidos devolvió identificadores de pedido duplicados."
                        );
                    }
                }

                copiaCargas[i] = new Carga(
                    cargas[i].PedidoId,
                    cargas[i].DestinoId
                );
            }

            cargasPendientes[indiceRecorrido] = copiaCargas;
            cargasObtenidas[indiceRecorrido] = true;

            if (copiaCargas.Length == 0)
            {
                recorrido.Estado = EstadoRecorrido.FINALIZADO;
                recorrido.MinutosTotales = 0;
            }

            GuardarEstado();

            return recorrido;
        }

        private void ValidarEstadoPersistido(
            EstadoPersistenciaRecorridos estado)
        {
            if (estado == null ||
                estado.Recorridos == null ||
                estado.CargasPendientes == null ||
                estado.ParadasEnProceso == null ||
                estado.MinutosAcumulados == null ||
                estado.ConfirmacionesEnProceso == null ||
                estado.CargasObtenidas == null)
            {
                throw new InvalidOperationException(
                    "El estado persistido contiene arreglos nulos."
                );
            }

            int cantidad = estado.Recorridos.Length;

            if (estado.CargasPendientes.Length != cantidad ||
                estado.ParadasEnProceso.Length != cantidad ||
                estado.MinutosAcumulados.Length != cantidad ||
                estado.ConfirmacionesEnProceso.Length != cantidad ||
                estado.CargasObtenidas.Length != cantidad)
            {
                throw new InvalidOperationException(
                    "Los arreglos del estado persistido tienen tamaños incompatibles."
                );
            }

            for (int i = 0; i < cantidad; i++)
            {
                Recorrido recorrido = estado.Recorridos[i];

                if (recorrido == null ||
                    recorrido.Paradas == null ||
                    string.IsNullOrWhiteSpace(recorrido.RecorridoId) ||
                    string.IsNullOrWhiteSpace(recorrido.SedeId) ||
                    string.IsNullOrWhiteSpace(recorrido.OrigenId) ||
                    string.IsNullOrWhiteSpace(recorrido.UbicacionActualId))
                {
                    throw new InvalidOperationException(
                        "El estado contiene un recorrido inválido."
                    );
                }

                for (int j = i + 1; j < cantidad; j++)
                {
                    if (estado.Recorridos[j] != null &&
                        string.Equals(
                            recorrido.RecorridoId,
                            estado.Recorridos[j].RecorridoId,
                            StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            "El estado contiene identificadores de recorrido duplicados."
                        );
                    }
                }

                if (recorrido.Estado != EstadoRecorrido.EN_CURSO &&
                    recorrido.Estado != EstadoRecorrido.FINALIZADO &&
                    recorrido.Estado != EstadoRecorrido.BLOQUEADO)
                {
                    throw new InvalidOperationException(
                        "El recorrido contiene un estado desconocido."
                    );
                }

                if (estado.MinutosAcumulados[i] < 0)
                {
                    throw new InvalidOperationException(
                        "Los minutos acumulados no pueden ser negativos."
                    );
                }

                string ubicacionEsperada = recorrido.OrigenId;
                int minutosAnteriores = 0;

                for (int j = 0; j < recorrido.Paradas.Length; j++)
                {
                    Parada paradaCompletada = recorrido.Paradas[j];

                    if (paradaCompletada == null ||
                        string.IsNullOrWhiteSpace(paradaCompletada.DestinoId) ||
                        paradaCompletada.Camino == null ||
                        paradaCompletada.Camino.Length == 0 ||
                        paradaCompletada.PedidoIds == null ||
                        paradaCompletada.PedidoIds.Length == 0)
                    {
                        throw new InvalidOperationException(
                            "El recorrido contiene una parada completada inválida."
                        );
                    }

                    if (paradaCompletada.MinutosTramo < 0 ||
                        paradaCompletada.MinutosAcumulados !=
                            minutosAnteriores + paradaCompletada.MinutosTramo ||
                        paradaCompletada.LlegadaEn !=
                            recorrido.CorteEn.AddMinutes(
                                paradaCompletada.MinutosAcumulados))
                    {
                        throw new InvalidOperationException(
                            "Una parada completada contiene tiempos inconsistentes."
                        );
                    }

                    if (paradaCompletada.Camino[0] != ubicacionEsperada)
                    {
                        throw new InvalidOperationException(
                            "El camino de una parada no coincide con la ubicación anterior."
                        );
                    }

                    ubicacionEsperada =
                        paradaCompletada.Camino[
                            paradaCompletada.Camino.Length - 1
                        ];

                    for (int k = 0; k < paradaCompletada.PedidoIds.Length; k++)
                    {
                        if (string.IsNullOrWhiteSpace(
                            paradaCompletada.PedidoIds[k]))
                        {
                            throw new InvalidOperationException(
                                "Una parada completada contiene un pedido vacío."
                            );
                        }

                        for (int m = k + 1;
                            m < paradaCompletada.PedidoIds.Length;
                            m++)
                        {
                            if (paradaCompletada.PedidoIds[k] ==
                                paradaCompletada.PedidoIds[m])
                            {
                                throw new InvalidOperationException(
                                    "Una parada completada contiene pedidos duplicados."
                                );
                            }
                        }
                    }

                    for (int anterior = 0; anterior < j; anterior++)
                    {
                        Parada paradaAnterior = recorrido.Paradas[anterior];

                        for (int k = 0; k < paradaCompletada.PedidoIds.Length; k++)
                        {
                            for (int m = 0; m < paradaAnterior.PedidoIds.Length; m++)
                            {
                                if (paradaCompletada.PedidoIds[k] ==
                                    paradaAnterior.PedidoIds[m])
                                {
                                    throw new InvalidOperationException(
                                        "Un pedido aparece en más de una parada completada."
                                    );
                                }
                            }
                        }
                    }

                    minutosAnteriores = paradaCompletada.MinutosAcumulados;
                }

                if (ubicacionEsperada != recorrido.UbicacionActualId ||
                    minutosAnteriores != estado.MinutosAcumulados[i])
                {
                    throw new InvalidOperationException(
                        "La ubicación o los minutos acumulados no coinciden con las paradas completadas."
                    );
                }

                Carga[] cargas = estado.CargasPendientes[i];
                Parada? parada = estado.ParadasEnProceso[i];
                bool[] confirmaciones = estado.ConfirmacionesEnProceso[i];

                if (cargas == null || confirmaciones == null)
                {
                    throw new InvalidOperationException(
                        "Las cargas o confirmaciones persistidas son nulas."
                    );
                }

                if (!estado.CargasObtenidas[i] &&
                    (cargas.Length != 0 ||
                    parada != null ||
                    confirmaciones.Length != 0))
                {
                    throw new InvalidOperationException(
                        "Un recorrido sin cargas obtenidas contiene datos de planificación."
                    );
                }

                if (parada == null && confirmaciones.Length != 0)
                {
                    throw new InvalidOperationException(
                        "Existen confirmaciones sin una parada en proceso."
                    );
                }

                if (parada != null)
                {
                    if (parada.Camino == null ||
                        parada.Camino.Length == 0 ||
                        parada.PedidoIds == null ||
                        parada.PedidoIds.Length == 0 ||
                        confirmaciones.Length != parada.PedidoIds.Length)
                    {
                        throw new InvalidOperationException(
                            "La parada en proceso o sus confirmaciones son inválidas."
                        );
                    }

                    string? nodoDestino =
                        constructor.ObtenerNodoDestino(parada.DestinoId);

                    if (nodoDestino == null ||
                        parada.Camino[0] != recorrido.UbicacionActualId ||
                        parada.Camino[parada.Camino.Length - 1] != nodoDestino ||
                        parada.MinutosTramo < 0 ||
                        parada.MinutosAcumulados !=
                            estado.MinutosAcumulados[i] + parada.MinutosTramo ||
                        parada.LlegadaEn !=
                            recorrido.CorteEn.AddMinutes(
                                parada.MinutosAcumulados))
                    {
                        throw new InvalidOperationException(
                            "La parada en proceso contiene un camino o tiempos inconsistentes."
                        );
                    }

                    for (int j = 0; j < parada.PedidoIds.Length; j++)
                    {
                        if (string.IsNullOrWhiteSpace(parada.PedidoIds[j]))
                        {
                            throw new InvalidOperationException(
                                "La parada contiene un identificador de pedido vacío."
                            );
                        }

                        for (int k = j + 1; k < parada.PedidoIds.Length; k++)
                        {
                            if (parada.PedidoIds[j] == parada.PedidoIds[k])
                            {
                                throw new InvalidOperationException(
                                    "La parada contiene pedidos duplicados."
                                );
                            }
                        }
                    }

                    for (int j = 0; j < parada.PedidoIds.Length; j++)
                    {
                        for (int k = 0; k < recorrido.Paradas.Length; k++)
                        {
                            Parada paradaCompletada = recorrido.Paradas[k];

                            for (int m = 0; m < paradaCompletada.PedidoIds.Length; m++)
                            {
                                if (parada.PedidoIds[j] ==
                                    paradaCompletada.PedidoIds[m])
                                {
                                    throw new InvalidOperationException(
                                        "Un pedido aparece en una parada completada y en otra en proceso."
                                    );
                                }
                            }
                        }
                    }

                    for (int j = 0; j < parada.PedidoIds.Length; j++)
                    {
                        bool pedidoPendiente = false;

                        for (int k = 0; k < cargas.Length; k++)
                        {
                            if (cargas[k] == null)
                            {
                                throw new InvalidOperationException(
                                    "El estado contiene una carga nula."
                                );
                            }

                            if (cargas[k].PedidoId == parada.PedidoIds[j] &&
                                cargas[k].DestinoId == parada.DestinoId)
                            {
                                pedidoPendiente = true;
                                break;
                            }
                        }

                        if (!pedidoPendiente)
                        {
                            throw new InvalidOperationException(
                                "La parada contiene un pedido que no está pendiente."
                            );
                        }
                    }
                }

                for (int j = 0; j < cargas.Length; j++)
                {
                    if (cargas[j] == null ||
                        string.IsNullOrWhiteSpace(cargas[j].PedidoId) ||
                        string.IsNullOrWhiteSpace(cargas[j].DestinoId))
                    {
                        throw new InvalidOperationException(
                            "El estado contiene una carga inválida."
                        );
                    }

                    for (int k = 0; k < recorrido.Paradas.Length; k++)
                    {
                        Parada paradaCompletada = recorrido.Paradas[k];

                        for (int m = 0; m < paradaCompletada.PedidoIds.Length; m++)
                        {
                            if (cargas[j].PedidoId == paradaCompletada.PedidoIds[m])
                            {
                                throw new InvalidOperationException(
                                    "Un pedido completado todavía aparece entre las cargas pendientes."
                                );
                            }
                        }
                    }

                    for (int k = j + 1; k < cargas.Length; k++)
                    {
                        if (cargas[j].PedidoId == cargas[k].PedidoId)
                        {
                            throw new InvalidOperationException(
                                "El estado contiene pedidos pendientes duplicados."
                            );
                        }
                    }
                }

                if (recorrido.Estado == EstadoRecorrido.BLOQUEADO &&
                    recorrido.Motivo == null)
                {
                    throw new InvalidOperationException(
                        "Un recorrido bloqueado debe tener un motivo."
                    );
                }

                if (recorrido.Estado != EstadoRecorrido.BLOQUEADO &&
                    recorrido.Motivo != null)
                {
                    throw new InvalidOperationException(
                        "Un recorrido que no está bloqueado no debe tener un motivo de bloqueo."
                    );
                }

                if (recorrido.Estado != EstadoRecorrido.FINALIZADO &&
                    recorrido.MinutosTotales != null)
                {
                    throw new InvalidOperationException(
                        "Un recorrido sin finalizar no debe tener minutos totales."
                    );
                }

                if (recorrido.Estado == EstadoRecorrido.FINALIZADO)
                {
                    if (!estado.CargasObtenidas[i] ||
                        cargas.Length != 0 ||
                        parada != null ||
                        recorrido.MinutosTotales == null ||
                        recorrido.MinutosTotales != estado.MinutosAcumulados[i])
                    {
                        throw new InvalidOperationException(
                            "El recorrido finalizado contiene un estado inconsistente."
                        );
                    }
                }

                if (recorrido.Estado == EstadoRecorrido.EN_CURSO &&
                    estado.CargasObtenidas[i] &&
                    cargas.Length == 0 &&
                    parada == null)
                {
                    throw new InvalidOperationException(
                        "Un recorrido sin cargas pendientes debería estar finalizado."
                    );
                }
            }
        }
    }
}