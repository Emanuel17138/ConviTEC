export function elemento(tag, texto, clase) {
    const e = document.createElement(tag);
    if (texto != null) e.textContent = texto;
    if (clase) e.className = clase;
    return e;
}
export const moneda = centimos => new Intl.NumberFormat("es-CR",
    { style: "currency", currency: "CRC", minimumFractionDigits: 2 }).format(centimos / 100);
export const fecha = valor => new Intl.DateTimeFormat("es-CR", {
    timeZone: "America/Costa_Rica", dateStyle: "short", timeStyle: "short"
}).format(new Date(valor));
export function boton(texto, actuar, estilo) {
    const b = elemento("button", texto, estilo);
    b.type = "button";
    b.addEventListener("click", async () => {
        b.disabled = true;
        try { await actuar(); } finally { b.disabled = false; }
    });
    return b;
}
export function seccion(padre, titulo) {
    const s = elemento("section");
    s.append(elemento("h2", titulo));
    padre.append(s);
    return s;
}
export function tabla(padre, columnas, filas, celdas, vacio = "No hay registros en esta sede.") {
    if (!filas.length) { padre.append(elemento("p", vacio, "vacio")); return; }
    const marco = elemento("div", null, "tabla"), t = elemento("table");
    const cabecera = t.createTHead().insertRow(), cuerpo = t.createTBody();
    for (const nombre of columnas) {
        const th = elemento("th", nombre); th.scope = "col"; cabecera.append(th);
    }
    for (const fila of filas) {
        const tr = cuerpo.insertRow();
        for (const valor of celdas(fila)) {
            const td = tr.insertCell();
            if (valor instanceof Node) td.append(valor); else td.textContent = valor ?? "—";
        }
    }
    marco.append(t); padre.append(marco);
}
export function datos(padre, pares) {
    const lista = elemento("dl", null, "datos");
    for (const [etiqueta, valor] of pares) {
        const campo = elemento("div");
        campo.append(elemento("dt", etiqueta), elemento("dd", valor ?? "—"));
        lista.append(campo);
    }
    padre.append(lista);
}
export function aviso(padre, mensaje, error = false) {
    const p = elemento("p", mensaje, error ? "error" : "nota");
    p.setAttribute("role", error ? "alert" : "status"); padre.append(p);
}
export async function api(ruta, cuerpo) {
    const opciones = cuerpo === undefined ? { cache: "no-store" } : {
        method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(cuerpo)
    };
    let r;
    try { r = await fetch("/api/v1/" + ruta, opciones); }
    catch { throw new Error("No hay comunicación con la sede. Compruebe que el servidor siga en ejecución."); }
    let json = null;
    try { json = await r.json(); } catch { /* cuerpo vacío o que no es JSON */ }
    if (!r.ok) {
        const error = new Error(json?.mensaje || ("Error HTTP " + r.status));
        error.definitivo = [400, 404, 409, 422].includes(r.status);
        throw error;
    }
    if (json === null) throw new Error("La sede devolvió una respuesta que no es JSON.");
    return json;
}
export function campo(nombre, control) {
    const label = elemento("label", nombre);
    label.append(control); return label;
}
export function cantidad() {
    const input = elemento("input");
    Object.assign(input, { type: "number", min: "1", max: "2147483647", step: "1", value: "1", required: true });
    return input;
}
export function uuid() {
    if (crypto.randomUUID) return crypto.randomUUID();
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = (bytes[6] & 15) | 64; bytes[8] = (bytes[8] & 63) | 128;
    const hex = Array.from(bytes, n => n.toString(16).padStart(2, "0")).join("");
    return [hex.slice(0,8),hex.slice(8,12),hex.slice(12,16),hex.slice(16,20),hex.slice(20)].join("-");
}
export function detalleLineas(lineas) {
    const d = elemento("details", null, "detalle");
    d.append(elemento("summary", "Productos (" + lineas.length + ")"));
    tabla(d, ["Producto", "Cantidad", "Precio unitario", "Importe"], lineas,
        l => [l.nombre + " · " + l.productoId, l.cantidad, moneda(l.precioUnitarioCentimos), moneda(l.precioUnitarioCentimos * l.cantidad)]);
    return d;
}
