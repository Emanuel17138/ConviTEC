import { api, elemento, seccion, tabla, boton, aviso, fecha, datos, uuid } from "./vista.js";

const COLUMNAS = ["Destino", "Camino", "Pedidos", "Tramo", "Acumulado", "Llegada"];
const fila = p => [p.destinoId, p.camino.join(" → "), p.pedidoIds.join(", "), p.minutosTramo + " min",
    p.minutosAcumulados + " min", fecha(p.llegadaEn)];

function paradas(padre, filas) {
    tabla(padre, COLUMNAS, filas, fila, "Todavía no hay paradas completadas.");
}

export async function recorridos(padre, sede) {
    const iniciar = seccion(padre, "Nueva salida"), resultado = elemento("div");
    // La solicitud se conserva en la pestaña hasta que Rutas la confirma: reintentar tras un fallo repite el
    // mismo recorrido (mismo identificador y misma hora de corte) y no crea otro.
    const clave = "convitec:" + sede + ":recorrido-iniciado";
    iniciar.append(elemento("p", "Toma los pedidos pendientes de despacho creados hasta ahora y calcula el recorrido."),
        boton("Iniciar recorrido", async () => {
            resultado.replaceChildren();
            const intento = JSON.parse(sessionStorage.getItem(clave)) ??
                { recorridoId: uuid(), corteEn: new Date().toISOString() };
            sessionStorage.setItem(clave, JSON.stringify(intento));
            try {
                const r = await api("recorridos", intento);
                sessionStorage.removeItem(clave);
                location.hash = "#recorrido/" + encodeURIComponent(r.recorridoId);
            } catch (error) {
                if (error.definitivo) sessionStorage.removeItem(clave);
                aviso(resultado, error.message, true);
            }
        }, "primario"), resultado);

    const filas = await api("recorridos");
    tabla(seccion(padre, "Salidas de la sede"), ["Salida", "Origen", "Ubicación actual", "Estado", "Duración", "Recorrido"], filas, r => {
        const a = elemento("a", "Ver recorrido");
        a.href = "#recorrido/" + encodeURIComponent(r.recorridoId);
        return [fecha(r.corteEn), r.origenId, r.ubicacionActualId, r.estado, r.minutosTotales == null ? "En cálculo" : r.minutosTotales + " min", a];
    });
}

export async function recorrido(padre, sede, id) {
    const ruta = "recorridos/" + encodeURIComponent(id), r = await api(ruta);
    const s = seccion(padre, "Salida del " + fecha(r.corteEn));
    datos(s, [["Sede", r.sedeId], ["Origen", r.origenId], ["Ubicación actual", r.ubicacionActualId],
        ["Estado", r.estado], ["Total", r.minutosTotales == null ? "Pendiente" : r.minutosTotales + " min"]]);
    if (r.motivo) aviso(s, r.motivo.mensaje, true);
    paradas(seccion(padre, "Paradas completadas"), r.paradas);
    const siguiente = seccion(padre, "Siguiente entrega"), resultado = elemento("div");

    // Cada pedido de la parada se confirma por separado; Rutas avisa a Pedidos y este registra la venta.
    function confirmaciones(p) {
        const contenedor = elemento("div", null, "acciones");
        for (const pedidoId of p.pedidoIds) {
            contenedor.append(boton("Confirmar entrega " + pedidoId.slice(0, 8), async () => {
                try {
                    await api(ruta + "/entregas", { pedidoId });
                    window.dispatchEvent(new Event("hashchange"));
                } catch (error) { aviso(resultado, error.message, true); }
            }, "primario"));
        }
        return contenedor;
    }

    siguiente.append(boton("Calcular siguiente punto", async () => {
        resultado.replaceChildren();
        try {
            const { parada } = await api(ruta + "/siguiente");
            if (parada) tabla(resultado, [...COLUMNAS, "Entrega"], [parada], p => [...fila(p), confirmaciones(p)]);
            else aviso(resultado, "No hay otra entrega prevista.");
        } catch (error) { aviso(resultado, error.message, true); }
    }), resultado);
}
