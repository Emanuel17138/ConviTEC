import { api, elemento, seccion, tabla, boton, aviso, fecha, datos } from "./vista.js";

function paradas(padre, filas) {
    tabla(padre, ["Destino", "Camino", "Pedidos", "Tramo", "Acumulado", "Llegada"], filas,
        p => [p.destinoId, p.camino.join(" → "), p.pedidoIds.join(", "), p.minutosTramo + " min",
            p.minutosAcumulados + " min", fecha(p.llegadaEn)], "Todavía no hay paradas completadas.");
}

export async function recorridos(padre) {
    const filas = await api("recorridos");
    tabla(seccion(padre, "Salidas de la sede"), ["Salida", "Origen", "Ubicación actual", "Estado", "Duración", "Recorrido"], filas, r => {
        const a = elemento("a", "Ver recorrido");
        a.href = "#recorrido/" + encodeURIComponent(r.recorridoId);
        return [fecha(r.corteEn), r.origenId, r.ubicacionActualId, r.estado, r.minutosTotales == null ? "En cálculo" : r.minutosTotales + " min", a];
    });
}

export async function recorrido(padre, id) {
    const ruta = "recorridos/" + encodeURIComponent(id), r = await api(ruta);
    const s = seccion(padre, "Salida del " + fecha(r.corteEn));
    datos(s, [["Sede", r.sedeId], ["Origen", r.origenId], ["Ubicación actual", r.ubicacionActualId],
        ["Estado", r.estado], ["Total", r.minutosTotales == null ? "Pendiente" : r.minutosTotales + " min"]]);
    if (r.motivo) aviso(s, r.motivo.mensaje, true);
    paradas(seccion(padre, "Paradas completadas"), r.paradas);
    const siguiente = seccion(padre, "Siguiente entrega"), resultado = elemento("div");
    siguiente.append(boton("Calcular siguiente punto", async () => {
        resultado.replaceChildren();
        try {
            const { parada } = await api(ruta + "/siguiente");
            if (parada) paradas(resultado, [parada]); else aviso(resultado, "No hay otra entrega prevista.");
        } catch (error) { aviso(resultado, error.message, true); }
    }), resultado);
}
