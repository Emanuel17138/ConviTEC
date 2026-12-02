import { api, elemento, boton, aviso } from "./vista.js";
import { inventario, catalogo } from "./inventario.js";
import { ventas } from "./ventas.js";
import { nuevoPedido, listarPedidos, mostrarPedido } from "./pedidos.js";
import { recorridos, recorrido } from "./recorridos.js";

const pantallas = {
    ventas: ["Ventas y estadísticas", ventas],
    inventario: ["Inventario local", inventario],
    catalogo: ["Catálogo global", catalogo],
    nuevo: ["Nuevo pedido", nuevoPedido],
    pedidos: ["Historial de pedidos", p => listarPedidos(p, false)],
    pendientes: ["Entregas pendientes", p => listarPedidos(p, true)],
    pedido: ["Detalle de pedido", (p, sede, id) => mostrarPedido(p, id)],
    recorridos: ["Recorridos", recorridos],
    recorrido: ["Detalle de recorrido", (p, sede, id) => recorrido(p, sede, id)]
};
async function abrir(evento) {
    const [ruta, id] = location.hash.slice(1).split("/");
    if (ruta === "contenido") return;
    const clave = Object.hasOwn(pantallas, ruta) ? ruta : "ventas";
    const [titulo, cargar] = pantallas[clave];
    const contenido = document.querySelector("main"), cabecera = elemento("div", null, "titulo");
    const cuerpo = elemento("div");
    cabecera.append(elemento("h1", titulo), boton("Actualizar", abrir));
    contenido.replaceChildren(cabecera, cuerpo);
    document.title = titulo + " · ConviTEC";
    for (const a of document.querySelectorAll("nav a")) {
        const grupo = clave === "pedido" ? "pedidos" : clave === "recorrido" ? "recorridos" : clave;
        if (a.hash === "#" + grupo) a.setAttribute("aria-current", "page"); else a.removeAttribute("aria-current");
    }
    const carga = elemento("p", "Cargando…"); carga.setAttribute("role", "status"); cuerpo.append(carga);
    try {
        const { sedeId } = await api("sede");
        if (!cuerpo.isConnected) return;
        document.querySelector("#sede").textContent = "Sede " + sedeId;
        if (clave === "pedido" && evento?.type === "pedido-confirmado" && evento.detail.pedidoId === id)
            await mostrarPedido(cuerpo, id, evento.detail);
        else await cargar(cuerpo, sedeId, id ? decodeURIComponent(id) : "");
    } catch (error) {
        const etiqueta = document.querySelector("#sede");
        if (etiqueta.textContent.startsWith("Consultando")) etiqueta.textContent = "Sede no disponible";
        aviso(cuerpo, error.message || "No se pudo consultar la sede.", true);
    }
    finally { carga.remove(); }
}
window.addEventListener("hashchange", abrir);
window.addEventListener("pedido-confirmado", abrir);
abrir();
