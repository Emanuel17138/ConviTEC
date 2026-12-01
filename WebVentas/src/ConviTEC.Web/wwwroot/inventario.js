import { api, elemento, seccion, tabla, boton, aviso, moneda, cantidad, campo, uuid } from "./vista.js";

export async function catalogo(padre) {
    const productos = await api("catalogo");
    tabla(seccion(padre, "Disponibilidad por sede"), ["Código", "Producto", "Categoría", "Precio", "Ofertas recibidas"], productos, p => {
        const ofertas = elemento("div");
        for (const o of p.ofertas)
            ofertas.append(elemento("div", o.sedeId + " · " + (o.disponible ? o.disponible + " disponibles" : "Agotado")));
        if (!p.ofertas.length) ofertas.textContent = "Sin oferta";
        return [p.producto.productoId, p.producto.nombre, p.producto.categoria, moneda(p.producto.precioUnitarioCentimos), ofertas];
    });
    if (productos.length) aviso(padre, "Una sede ausente todavía no tiene una oferta registrada para ese producto.");
}

export async function inventario(padre, sede) {
    const productos = await api("inventario");
    const s = seccion(padre, "Existencias locales");
    tabla(s, ["Producto", "Precio", "Existencia", "Reservada", "Disponible", "Reposición"], productos, p => {
        const id = p.producto.productoId, clave = "convitec:" + sede + ":reposicion:" + id;
        const celdas = [elemento("span", p.existencia), elemento("span", p.reservada), elemento("span", p.disponible)];
        const formulario = elemento("form"), unidades = cantidad(), mensaje = elemento("div");
        const guardado = JSON.parse(sessionStorage.getItem(clave));
        const enviar = elemento("button", guardado ? "Reintentar" : "Reponer");
        if (guardado) { unidades.value = guardado.cantidad; unidades.disabled = true; }
        formulario.append(campo("Cantidad", unidades), enviar, mensaje);
        formulario.addEventListener("submit", async e => {
            e.preventDefault(); if (enviar.disabled) return;
            const intento = JSON.parse(sessionStorage.getItem(clave)) ??
                { operacionId: uuid(), cantidad: Number(unidades.value) };
            sessionStorage.setItem(clave, JSON.stringify(intento));
            unidades.disabled = enviar.disabled = true; mensaje.replaceChildren();
            try {
                const confirmado = await api("inventario/" + encodeURIComponent(id) + "/reposiciones", intento);
                [confirmado.existencia, confirmado.reservada, confirmado.disponible].forEach((v,i) => celdas[i].textContent = v);
                sessionStorage.removeItem(clave); unidades.disabled = false; enviar.textContent = "Reponer";
                aviso(mensaje, "Reposición confirmada.");
            } catch (error) {
                if (error.definitivo) {
                    sessionStorage.removeItem(clave); unidades.disabled = false; enviar.textContent = "Reponer";
                } else enviar.textContent = "Reintentar";
                aviso(mensaje, error.message, true);
            } finally { enviar.disabled = false; }
        });
        return [p.producto.nombre + " · " + id, moneda(p.producto.precioUnitarioCentimos), ...celdas, formulario];
    });
}
