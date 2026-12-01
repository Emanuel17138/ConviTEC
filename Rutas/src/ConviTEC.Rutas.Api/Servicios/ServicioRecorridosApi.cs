
using System;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Recorridos;

namespace ConviTEC.Rutas.Api.Servicios
{
    public class ServicioRecorridosApi
    {
        private readonly ServicioRecorridos servicio;

        public ServicioRecorridosApi(ServicioRecorridos servicio)
        {
            this.servicio = servicio;
        }

        public Recorrido[] ObtenerRecorridos()
        {
            Recorrido[] recorridos = servicio.ObtenerRecorridos();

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
            return servicio.ObtenerRecorrido(recorridoId);
        }

        public Parada? ObtenerSiguienteParada(string recorridoId)
        {
            return servicio.ObtenerSiguienteParada(recorridoId);
        }
    }
}
