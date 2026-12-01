using System;

namespace ConviTEC.Ventas;

// La capacidad crece al doble. Solo el prefijo [0, Cantidad) contiene elementos.
internal sealed class Vector<T>
{
    private T[] datos = new T[8];
    internal int Cantidad { get; private set; }
    internal T this[int i]
    {
        get => datos[i];
        set => datos[i] = value;
    }

    internal void Agregar(T valor)
    {
        if (Cantidad == datos.Length) Array.Resize(ref datos, checked(Cantidad * 2));
        datos[Cantidad++] = valor;
    }

    internal T[] Copia()
    {
        var copia = new T[Cantidad];
        Array.Copy(datos, copia, Cantidad);
        return copia;
    }
}
