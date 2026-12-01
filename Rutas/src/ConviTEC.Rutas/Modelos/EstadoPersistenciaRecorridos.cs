
namespace ConviTEC.Rutas.Modelos
{
    public class EstadoPersistenciaRecorridos
    {
        public Recorrido[] Recorridos { get; set; }
        public Carga[][] CargasPendientes { get; set; }
        public Parada?[] ParadasEnProceso { get; set; }
        public int[] MinutosAcumulados { get; set; }
        public bool[][] ConfirmacionesEnProceso { get; set; }
        public bool[] CargasObtenidas { get; set; }

        public EstadoPersistenciaRecorridos()
        {
            Recorridos = new Recorrido[0];
            CargasPendientes = new Carga[0][];
            ParadasEnProceso = new Parada?[0];
            MinutosAcumulados = new int[0];
            ConfirmacionesEnProceso = new bool[0][];
            CargasObtenidas = new bool[0];
        }
    }
}
