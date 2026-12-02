using System;
using System.Collections.Generic;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Recorridos;

namespace ConviTEC.Rutas.Api.Servicios
{
    public class ServicioRecorridosApi
    {
        private readonly ServicioRecorridos servicio;
        private readonly bool modoDemostracion;

        // ServicioRecorridos guarda su estado en arreglos y no es seguro entre hilos. Kestrel atiende solicitudes
        // en paralelo, así que toda operación entra por este cerrojo.
        private readonly object cerrojo = new object();

        // En modo demostración la hora de llegada de una parada se considera alcanzada al confirmar la entrega,
        // en lugar de esperar los minutos simulados del recorrido. La hora y los minutos registrados no cambian.
        public ServicioRecorridosApi(ServicioRecorridos servicio, bool modoDemostracion = false)
        {
            this.servicio = servicio;
            this.modoDemostracion = modoDemostracion;
        }

        public Recorrido[] ObtenerRecorridos()
        {
            Recorrido[] recorridos;

            lock (cerrojo)
            {
                recorridos = servicio.ObtenerRecorridos();
            }

            // Ordenar por fecha de corte, del más reciente al más antiguo.
            for (int i = 0; i < recorridos.Length - 1; i++)
            {
                int indiceMayor = i;

                for (int j = i + 1; j < recorridos.Length; j++)
                {
                    if (recorridos[j].CorteEn > recorridos[indiceMayor].CorteEn)
                    {
                        indiceMayor = j;
                    }
                }

                if (indiceMayor != i)
                {
                    Recorrido temporal = recorridos[i];
                    recorridos[i] = recorridos[indiceMayor];
                    recorridos[indiceMayor] = temporal;
                }
            }

            return recorridos;
        }

        public Recorrido ObtenerRecorrido(string recorridoId)
        {
            lock (cerrojo)
            {
                return servicio.ObtenerRecorrido(recorridoId);
            }
        }

        public Parada? ObtenerSiguienteParada(string recorridoId)
        {
            lock (cerrojo)
            {
                return servicio.ObtenerSiguienteParada(recorridoId);
            }
        }

        // Si no se indica la hora de corte y el recorrido ya existe, se conserva la suya: así repetir la solicitud con
        // el mismo recorridoId (por ejemplo, tras un fallo de Pedidos) es idempotente y no choca con otra hora.
        public Recorrido IniciarRecorrido(
            string recorridoId,
            string sedeId,
            DateTimeOffset? corteEn)
        {
            lock (cerrojo)
            {
                DateTimeOffset corte = corteEn ?? DateTimeOffset.Now;

                if (corteEn == null)
                {
                    try
                    {
                        corte = servicio.ObtenerRecorrido(recorridoId).CorteEn;
                    }
                    catch (KeyNotFoundException)
                    {
                        // Recorrido nuevo: el corte es el momento actual.
                    }
                }

                servicio.IniciarRecorrido(recorridoId, sedeId, corte);

                return servicio.ObtenerRecorrido(recorridoId);
            }
        }

        public ResultadoEntrega RegistrarEntrega(string recorridoId, string pedidoId)
        {
            lock (cerrojo)
            {
                if (!modoDemostracion)
                {
                    return servicio.RegistrarEntrega(recorridoId, pedidoId);
                }

                DateTimeOffset ahora = DateTimeOffset.Now;
                Parada? parada = servicio.ObtenerSiguienteParada(recorridoId);

                if (parada != null && parada.LlegadaEn > ahora)
                {
                    ahora = parada.LlegadaEn;
                }

                return servicio.RegistrarEntrega(recorridoId, pedidoId, ahora);
            }
        }
    }
}
