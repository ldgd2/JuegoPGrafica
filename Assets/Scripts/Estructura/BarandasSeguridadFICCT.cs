using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Arregla las escaleras del modelo de la FICCT para que nadie se caiga por el hueco al saltar:
/// 1) Las barandas de vidrio y los pasamanos del modelo miden ~1 m (con un salto se pasaban por encima).
///    Se parten en tramos cortos y cada tramo recibe una barrera invisible que llega a ~2.7 m sobre el escalón.
/// 2) Se cierran los bordes que el modelo dejó SIN baranda: el extremo este del ojo de la escalera
///    principal y el borde del hueco en el 4.º piso.
/// La barrera es invisible: lo que se ve sigue siendo la baranda original.
/// </summary>
public static class BarandasSeguridadFICCT
{
    const float AlturaExtra = 1.7f;

    public static int Construir(GameObject edificio)
    {
        Transform raiz = new GameObject("Barandas_Seguridad").transform;
        raiz.SetParent(edificio.transform, true);
        int creadas = 0;

        // Marco alineado con los ejes del edificio (Blender X/Y/Z llevados a Unity).
        Quaternion marco = Quaternion.LookRotation(CoordenadasFICCT.Direccion(0f, 1f, 0f), CoordenadasFICCT.Direccion(0f, 0f, 1f));
        Quaternion inv = Quaternion.Inverse(marco);

        foreach (MeshFilter mf in edificio.GetComponentsInChildren<MeshFilter>(true))
        {
            string n = mf.gameObject.name;
            if (mf.sharedMesh == null || !(n.StartsWith("Escaleras_Barandas") || n.StartsWith("Escaleras_Pasamanos")))
            {
                continue;
            }

            List<FracturadorMallas.Resultado> tramos = FracturadorMallas.Partir(mf, new Vector3(1.2f, 0.8f, 1.2f), 0f);
            Dictionary<Vector3Int, Bounds> porColumna = new Dictionary<Vector3Int, Bounds>();
            foreach (FracturadorMallas.Resultado tramo in tramos)
            {
                // Límites del tramo en el marco del edificio (cajas finas aunque el modelo esté rotado).
                Vector3[] vs = tramo.malla.vertices;
                if (vs.Length == 0) continue;
                Bounds b = new Bounds(inv * mf.transform.TransformPoint(vs[0]), Vector3.zero);
                for (int i = 1; i < vs.Length; i++) b.Encapsulate(inv * mf.transform.TransformPoint(vs[i]));
                Object.Destroy(tramo.malla);

                // Se unen los trozos verticales de la misma columna (x,z) y del mismo tramo de escalera.
                Vector3Int clave = new Vector3Int(tramo.celda.x, Mathf.FloorToInt(b.min.y / 3f), tramo.celda.z);
                if (porColumna.TryGetValue(clave, out Bounds previo)) { previo.Encapsulate(b); porColumna[clave] = previo; }
                else porColumna[clave] = b;
            }

            foreach (Bounds b in porColumna.Values)
            {
                Vector3 tam = b.size;
                // Solo elementos lineales (paneles y barras), no postes sueltos diminutos.
                if (Mathf.Max(tam.x, tam.z) < 0.3f) continue;
                Vector3 centro = b.center + Vector3.up * (AlturaExtra * 0.5f);
                Vector3 tamFinal = new Vector3(Mathf.Max(tam.x, 0.12f), tam.y + AlturaExtra, Mathf.Max(tam.z, 0.12f));
                Crear(raiz, marco * centro, marco, tamFinal);
                creadas++;
            }
        }

        // Bordes sin baranda en el modelo (coordenadas Blender, Z arriba).
        float p1 = CoordenadasFICCT.PisoP1, p4 = CoordenadasFICCT.PisoP4;
        creadas += CajaBlender(raiz, -2.6f, -2.4f, -38.8f, -33.2f, p1, p4 + 2.4f);     // extremo este del ojo de la escalera principal
        creadas += CajaBlender(raiz, -2.6f, -2.4f, -44.85f, -38.8f, p4, p4 + 2.4f);    // 4.º piso: hueco sobre el tramo sur
        creadas += CajaBlender(raiz, -20.6f, -20.4f, -38.8f, -33.2f, p1, p4 + 2.4f);   // borde de los descansos sobre el ojo
        creadas += CajaBlender(raiz, -20.5f, -2.5f, -38.85f, -38.75f, p1, p4 + 2.4f);  // lado sur del ojo (cierra cualquier hueco)
        creadas += CajaBlender(raiz, -20.5f, -2.5f, -33.25f, -33.15f, p1, p4 + 2.4f);  // lado norte del ojo
        creadas += CajaBlender(raiz, 20.55f, 21.85f, 18.0f, 30.8f, p1, p4 + 2.4f);     // núcleo de la escalera de emergencia
        return creadas;
    }

    static int CajaBlender(Transform raiz, float x0, float x1, float y0, float y1, float z0, float z1)
    {
        Vector3 centro = CoordenadasFICCT.B((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
        Quaternion marco = Quaternion.LookRotation(CoordenadasFICCT.Direccion(0f, 1f, 0f), CoordenadasFICCT.Direccion(0f, 0f, 1f));
        float escala = (CoordenadasFICCT.B(1f, 0f, 0f) - CoordenadasFICCT.B(0f, 0f, 0f)).magnitude;
        // En el marco: x local = X Blender, y local = Z Blender (arriba), z local = Y Blender.
        Crear(raiz, centro, marco, new Vector3(x1 - x0, z1 - z0, y1 - y0) * escala);
        return 1;
    }

    static void Crear(Transform raiz, Vector3 centro, Quaternion rot, Vector3 tamano)
    {
        GameObject go = new GameObject("Baranda_Invisible");
        go.transform.SetParent(raiz, true);
        go.transform.SetPositionAndRotation(centro, rot);
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.size = tamano;
    }
}
