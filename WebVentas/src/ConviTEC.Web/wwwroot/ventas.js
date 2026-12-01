import { api, elemento, seccion, tabla, moneda, fecha, detalleLineas } from "./vista.js";

export async function ventas(padre) {
    const [historial, ingresos, productos, estrella, peores] = await Promise.all([
        api("ventas"), api("estadisticas/ingresos"), api("estadisticas/productos"),
        api("estadisticas/producto-estrella"), api("estadisticas/peores-pedidos")
    ]);
    const tarjetas = elemento("div", null, "metricas");
    for (const [titulo, valor] of [["Ingresos", moneda(ingresos.totalCentimos)], ["Pedidos entregados", historial.length],
        ["Producto estrella por ingresos", estrella.producto?.productoId ?? "Sin ventas"]]) {
        const t = elemento("div", titulo, "tarjeta"); t.append(elemento("strong", valor)); tarjetas.append(t);
    }
    padre.append(tarjetas);
    tabla(seccion(padre, "Historial de ventas"), ["Fecha de entrega", "Pedido", "Destino", "Traslado", "Total", "Detalle"], historial,
        v => [fecha(v.entregadoEn), v.pedidoId, v.destinoId, v.minutosTraslado ? v.minutosTraslado + " min" : "Sin traslado",
            moneda(v.totalCentimos), detalleLineas(v.lineas)], "Aún no se han registrado ventas en esta sede.");
    tabla(seccion(padre, "Productos más vendidos"), ["Producto", "Unidades", "Ingresos"], productos,
        p => [p.productoId, p.unidades, moneda(p.ingresosCentimos)]);
    tabla(seccion(padre, "Pedidos de menor rendimiento"), ["Pedido", "Total", "Traslado acumulado", "Colones por minuto"], peores,
        p => [p.pedidoId, moneda(p.totalCentimos), p.minutosTraslado + " min", moneda(p.colonesPorMinuto * 100)],
        "Sin entregas con tiempo de traslado positivo.");
}
