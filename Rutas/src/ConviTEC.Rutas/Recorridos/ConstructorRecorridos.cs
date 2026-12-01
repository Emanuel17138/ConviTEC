
using System;
using ConviTEC.Rutas.Grafo;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Recorridos
{
    public class ConstructorRecorridos
    {
        private readonly GrafoRutas grafo;
        private readonly Destino[] destinos;

        public ConstructorRecorridos(
            GrafoRutas grafo,
            Destino[] destinos)
        {
            if (grafo == null)
            {
                throw new ArgumentNullException(nameof(grafo));
            }

            if (destinos == null)
            {
                throw new ArgumentNullException(nameof(destinos));
            }

            this.grafo = grafo;

            this.destinos = new Destino[destinos.Length];

            for (int i = 0; i < destinos.Length; i++)
            {
                if (destinos[i] == null)
                {
                    this.destinos[i] = null!;
                }
                else
                {
                    this.destinos[i] = new Destino(
                        destinos[i].DestinoId,
                        destinos[i].NodoId
                    );
                }
            }

            ValidarDestinos();
        }

        private void ValidarDestinos()
        {
            Nodo[] nodos = grafo.ObtenerNodos();

            for (int i = 0; i < destinos.Length; i++)
            {
                if (destinos[i] == null)
                {
                    throw new ArgumentException(
                        "El catálogo contiene un destino nulo."
                    );
                }

                if (string.IsNullOrWhiteSpace(destinos[i].DestinoId))
                {
                    throw new ArgumentException(
                        "Un destino tiene un identificador vacío."
                    );
                }

                if (string.IsNullOrWhiteSpace(destinos[i].NodoId))
                {
                    throw new ArgumentException(
                        "Un destino tiene un nodo asociado vacío."
                    );
                }

                bool nodoExiste = false;

                for (int j = 0; j < nodos.Length; j++)
                {
                    if (nodos[j].NodoId == destinos[i].NodoId)
                    {
                        nodoExiste = true;
                        break;
                    }
                }

                if (!nodoExiste)
                {
                    throw new ArgumentException(
                        "El nodo asociado al destino no existe en el grafo."
                    );
                }

                for (int j = i + 1; j < destinos.Length; j++)
                {
                    if (destinos[j] != null &&
                        string.Equals(
                            destinos[i].DestinoId,
                            destinos[j].DestinoId,
                            StringComparison.Ordinal))
                    {
                        throw new ArgumentException(
                            "El catálogo contiene identificadores de destino duplicados."
                        );
                    }
                }
            }
        }

        private Destino? BuscarDestino(string destinoId)
        {
            for (int i = 0; i < destinos.Length; i++)
            {
                if (destinos[i].DestinoId == destinoId)
                {
                    return destinos[i];
                }
            }

            return null;
        }

        public string? ObtenerNodoDestino(string destinoId)
        {
            Destino? destino = BuscarDestino(destinoId);

            if (destino == null)
            {
                return null;
            }

            return destino.NodoId;
        }
       
        private int SeleccionarSiguienteDestino(
            string ubicacionActualId,
            Carga[] cargasPendientes)
        {
            int indiceSeleccionado = -1;
            int minutosMinimos = int.MaxValue;
            string? nodoSeleccionado = null;

            for (int i = 0; i < cargasPendientes.Length; i++)
            {
                string? nodoDestino = ObtenerNodoDestino(
                    cargasPendientes[i].DestinoId
                );

                if (nodoDestino == null)
                {
                    continue;
                }

                string[] camino = grafo.BuscarCamino(
                    ubicacionActualId,
                    nodoDestino,
                    out int minutos
                );

                if (camino.Length == 0 || minutos == int.MaxValue)
                {
                    continue;
                }

                if (minutos < minutosMinimos ||
                    (minutos == minutosMinimos &&
                    string.CompareOrdinal(nodoDestino, nodoSeleccionado) < 0))
                {
                    indiceSeleccionado = i;
                    minutosMinimos = minutos;
                    nodoSeleccionado = nodoDestino;
                }
            }

            return indiceSeleccionado;
        }

        private int ContarPedidosDestino(
            Carga[] cargas,
            string destinoId)
        {
            int cantidad = 0;

            for (int i = 0; i < cargas.Length; i++)
            {
                if (string.Equals(
                    cargas[i].DestinoId,
                    destinoId,
                    StringComparison.Ordinal))
                {
                    cantidad++;
                }
            }

            return cantidad;
        }

        private string[] ObtenerPedidosDestino(
            Carga[] cargas,
            string destinoId)
        {
            int cantidad = ContarPedidosDestino(cargas, destinoId);

            string[] pedidoIds = new string[cantidad];

            int indice = 0;

            for (int i = 0; i < cargas.Length; i++)
            {
                if (string.Equals(
                    cargas[i].DestinoId,
                    destinoId,
                    StringComparison.Ordinal))
                {
                    pedidoIds[indice] = cargas[i].PedidoId;
                    indice++;
                }
            }
            OrdenarPedidosOrdinal(pedidoIds);

            return pedidoIds;
        }

        private void OrdenarPedidosOrdinal(string[] pedidoIds)
        {
            for (int i = 0; i < pedidoIds.Length - 1; i++)
            {
                int indiceMenor = i;

                for (int j = i + 1; j < pedidoIds.Length; j++)
                {
                    if (string.CompareOrdinal(
                        pedidoIds[j],
                        pedidoIds[indiceMenor]) < 0)
                    {
                        indiceMenor = j;
                    }
                }

                if (indiceMenor != i)
                {
                    string temporal = pedidoIds[i];
                    pedidoIds[i] = pedidoIds[indiceMenor];
                    pedidoIds[indiceMenor] = temporal;
                }
            }
        }

        private string[] ObtenerCaminoDestino(
            string ubicacionActualId,
            string destinoId,
            out int minutosTotales)
        {
            string? nodoDestino = ObtenerNodoDestino(destinoId);

            if (nodoDestino == null)
            {
                minutosTotales = -1;
                return new string[0];
            }

            return grafo.BuscarCamino(
                ubicacionActualId,
                nodoDestino,
                out minutosTotales
            );
        }

        private Parada ConstruirParada(
            string ubicacionActualId,
            string destinoId,
            Carga[] cargasPendientes,
            int minutosAcumulados,
            DateTimeOffset corteEn)
        {
            string[] camino = ObtenerCaminoDestino(
                ubicacionActualId,
                destinoId,
                out int minutosTramo
            );

            string[] pedidoIds = ObtenerPedidosDestino(
                cargasPendientes,
                destinoId
            );

            int minutosTotales = minutosAcumulados + minutosTramo;

            DateTimeOffset llegadaEn = corteEn.AddMinutes(minutosTotales);

            return new Parada(
                destinoId,
                camino,
                pedidoIds,
                minutosTramo,
                minutosTotales,
                llegadaEn
            );
        }

        private Carga[] EliminarCargasDestino(
            Carga[] cargas,
            string destinoId)
        {
            int cantidadRestante = cargas.Length -
                ContarPedidosDestino(cargas, destinoId);

            Carga[] restantes = new Carga[cantidadRestante];

            int indice = 0;

            for (int i = 0; i < cargas.Length; i++)
            {
                if (!string.Equals(
                    cargas[i].DestinoId,
                    destinoId,
                    StringComparison.Ordinal))
                {
                    restantes[indice] = cargas[i];
                    indice++;
                }
            }

            return restantes;
        }

        public Parada ConstruirSiguienteParada(
            string ubicacionActualId,
            Carga[] cargasPendientes,
            int minutosAcumulados,
            DateTimeOffset corteEn)
        {
            if (cargasPendientes == null)
            {
                throw new ArgumentNullException(nameof(cargasPendientes));
            }

            if (cargasPendientes.Length == 0)
            {
                throw new ArgumentException(
                    "No existen cargas pendientes para construir una parada."
                );
            }

            if (string.IsNullOrWhiteSpace(ubicacionActualId))
            {
                throw new ArgumentException(
                    "La ubicación actual no puede estar vacía."
                );
            }

            int indiceSeleccionado = SeleccionarSiguienteDestino(
                ubicacionActualId,
                cargasPendientes
            );

            if (indiceSeleccionado == -1)
            {
                throw new InvalidOperationException(
                    "No existen destinos conocidos y alcanzables."
                );
            }

            string destinoId =
                cargasPendientes[indiceSeleccionado].DestinoId;

            return ConstruirParada(
                ubicacionActualId,
                destinoId,
                cargasPendientes,
                minutosAcumulados,
                corteEn
            );
        }

        public Parada[] ConstruirParadas(
            string origenId,
            Carga[] cargas,
            DateTimeOffset corteEn,
            out int minutosTotales)
        {
            if (cargas == null)
            {
                throw new ArgumentNullException(nameof(cargas));
            }

            if (string.IsNullOrWhiteSpace(origenId))
            {
                throw new ArgumentException(
                    "El identificador del nodo de origen no puede estar vacío.",
                    nameof(origenId)
                );
            }

            Nodo[] nodos = grafo.ObtenerNodos();

            bool origenExiste = false;

            for (int i = 0; i < nodos.Length; i++)
            {
                if (nodos[i].NodoId == origenId)
                {
                    origenExiste = true;
                    break;
                }
            }

            if (!origenExiste)
            {
                throw new ArgumentException(
                    "El nodo de origen no existe en el grafo.",
                    nameof(origenId)
                );
            }

            // Primera pasada: validar cada carga individualmente.
            for (int i = 0; i < cargas.Length; i++)
            {
                if (cargas[i] == null)
                {
                    throw new ArgumentException(
                        "La lista de cargas contiene un elemento nulo.",
                        nameof(cargas)
                    );
                }

                if (string.IsNullOrWhiteSpace(cargas[i].PedidoId))
                {
                    throw new ArgumentException(
                        "Una carga tiene un identificador de pedido vacío.",
                        nameof(cargas)
                    );
                }

                if (string.IsNullOrWhiteSpace(cargas[i].DestinoId))
                {
                    throw new ArgumentException(
                        "Una carga tiene un identificador de destino vacío.",
                        nameof(cargas)
                    );
                }
            }

            // Segunda pasada: detectar identificadores de pedido duplicados.
            for (int i = 0; i < cargas.Length; i++)
            {
                for (int j = i + 1; j < cargas.Length; j++)
                {
                    if (string.Equals(
                        cargas[i].PedidoId,
                        cargas[j].PedidoId,
                        StringComparison.Ordinal))
                    {
                        throw new ArgumentException(
                            "La lista de cargas contiene identificadores de pedido duplicados.",
                            nameof(cargas)
                        );
                    }
                }
            }

            Parada[] paradas = new Parada[cargas.Length];

            Carga[] cargasPendientes = cargas;

            string ubicacionActualId = origenId;

            int minutosAcumulados = 0;
            int cantidadParadas = 0;

            while (cargasPendientes.Length > 0)
            {
                int indiceSeleccionado = SeleccionarSiguienteDestino(
                    ubicacionActualId,
                    cargasPendientes
                );

                if (indiceSeleccionado == -1)
                {
                    throw new InvalidOperationException(
                        "Existen cargas con destinos desconocidos o inalcanzables."
                    );
                }

                string destinoId =
                    cargasPendientes[indiceSeleccionado].DestinoId;

                Parada parada = ConstruirParada(
                    ubicacionActualId,
                    destinoId,
                    cargasPendientes,
                    minutosAcumulados,
                    corteEn
                );

                paradas[cantidadParadas] = parada;
                cantidadParadas++;

                minutosAcumulados = parada.MinutosAcumulados;

                ubicacionActualId = ObtenerNodoDestino(destinoId)!;

                cargasPendientes = EliminarCargasDestino(
                    cargasPendientes,
                    destinoId
                );
            }

            minutosTotales = minutosAcumulados;

            Parada[] resultado = new Parada[cantidadParadas];

            for (int i = 0; i < cantidadParadas; i++)
            {
                resultado[i] = paradas[i];
            }

            return resultado;
        }

    }
}
