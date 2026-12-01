import { api, elemento, seccion, tabla, boton, aviso, moneda, fecha, cantidad, campo, uuid, datos, detalleLineas } from "./vista.js";

function enlace(pedido) {
    const a = elemento("a", pedido.pedidoId);
    a.href = "#pedido/" + encodeURIComponent(pedido.pedidoId);
    return a;
}

export async function listarPedidos(padre, pendientes) {
    const filas = await api(pendientes ? "pedidos/pendientes" : "pedidos");
    tabla(seccion(padre, pendientes ? "Por despachar y en reparto" : "Pedidos registrados"),
        ["Pedido", "Creado", "Destino", "Estado", "Total", "Productos"], filas,
        p => [enlace(p), fecha(p.creadoEn), p.destinoId, p.estado, moneda(p.totalCentimos), detalleLineas(p.lineas)]);
}

export async function mostrarPedido(padre, id, inicial) {
    async function consultar(primero) {
        if (!padre.isConnected) return;
        try {
            const p = primero ?? await api("pedidos/" + encodeURIComponent(id));
            if (!padre.isConnected) return;
            padre.replaceChildren();
            const s = seccion(padre, "Pedido " + p.pedidoId);
            datos(s, [["Estado", p.estado], ["Sede receptora", p.sedeId], ["Destino", p.destinoId],
                ["Creación", fecha(p.creadoEn)], ["Total", moneda(p.totalCentimos)]]);
            if (p.motivo) aviso(s, p.motivo.mensaje, true);
            s.append(detalleLineas(p.lineas));
            tabla(seccion(padre, "Abastecimiento por sede"), ["Proveedora", "Producto", "Cantidad"], p.asignaciones,
                a => [a.sedeId, a.productoId, a.cantidad], "Aún no hay asignaciones.");
            if (["RESERVANDO", "CONFIRMANDO", "CANCELANDO"].includes(p.estado)) {
                aviso(s, "Consultando el resultado del pedido…");
                setTimeout(() => consultar(), 2000);
            }
        } catch (error) {
            if (padre.isConnected) {
                aviso(padre, error.message, true);
                padre.append(boton("Volver a consultar", () => consultar()));
            }
        }
    }
    await consultar(inicial);
}

export async function nuevoPedido(padre, sede) {
    const clave = "convitec:" + sede + ":pedido-enviado";
    async function enviar(intento) {
        const s = seccion(padre, "Solicitud de pedido");
        padre.replaceChildren(s);
        aviso(s, "Enviando la solicitud…");
        try {
            const p = await api("pedidos", intento);
            sessionStorage.removeItem(clave);
            if (!padre.isConnected) return;
            history.replaceState(null, "", "#pedido/" + encodeURIComponent(p.pedidoId));
            window.dispatchEvent(new CustomEvent("pedido-confirmado", {detail: p}));
        } catch (error) {
            s.replaceChildren(elemento("h2", "Solicitud de pedido"));
            aviso(s, error.message, true);
            if (error.definitivo) {
                sessionStorage.removeItem(clave);
                s.append(boton("Preparar otro pedido", () => location.reload()));
            } else s.append(boton("Reintentar la misma solicitud", () => enviar(intento)));
        }
    }
    const pendiente = JSON.parse(sessionStorage.getItem(clave));
    if (pendiente) {
        const s = seccion(padre, "Solicitud sin confirmar");
        datos(s, [["Solicitud", pendiente.solicitudId], ["Destino", pendiente.destinoId]]);
        tabla(s, ["Producto", "Cantidad"], pendiente.lineas, l => [l.productoId, l.cantidad]);
        s.append(boton("Reintentar la misma solicitud", () => enviar(pendiente), "primario")); return;
    }
    const [destinos, catalogo] = await Promise.all([api("destinos"), api("catalogo")]);
    if (!destinos.length || !catalogo.length) { aviso(padre, "Se necesita al menos un destino y un producto para crear el pedido."); return; }
    const form = elemento("form", null, "panel");
    const destino = elemento("select"); destino.required = true;
    destino.add(new Option("Seleccione un destino", ""));
    for (const d of destinos) destino.add(new Option(d.nombre, d.nodoId));
    const lineas = elemento("fieldset"), mensaje = elemento("div");
    lineas.append(elemento("legend", "Productos del pedido"));
    function agregar() {
        const fila = elemento("div", null, "linea"), producto = elemento("select"), unidades = cantidad();
        producto.required = true; producto.add(new Option("Seleccione un producto", ""));
        for (const { producto: p } of catalogo)
            producto.add(new Option(p.nombre + " · " + moneda(p.precioUnitarioCentimos), p.productoId));
        fila.append(campo("Producto", producto), campo("Cantidad", unidades), boton("Quitar", () => fila.remove()));
        lineas.append(fila);
    }
    agregar();
    const confirmar = elemento("button", "Enviar pedido", "primario");
    const acciones = elemento("div", null, "acciones");
    acciones.append(boton("Agregar producto", agregar), confirmar);
    form.append(campo("Destino de entrega", destino), lineas, acciones, mensaje); padre.append(form);
    form.addEventListener("submit", async e => {
        e.preventDefault(); if (confirmar.disabled) return;
        mensaje.replaceChildren();
        const items = [];
        for (const fila of lineas.querySelectorAll(".linea")) {
            const productoId = fila.querySelector("select").value;
            if (items.some(l => l.productoId === productoId)) { aviso(mensaje, "Cada producto debe aparecer una sola vez.", true); return; }
            items.push({ productoId, cantidad: Number(fila.querySelector("input").value) });
        }
        if (!items.length) { aviso(mensaje, "Agregue al menos un producto.", true); return; }
        confirmar.disabled = true;
        const intento = { solicitudId: uuid(), destinoId: destino.value, lineas: items };
        sessionStorage.setItem(clave, JSON.stringify(intento)); await enviar(intento);
    });
}
