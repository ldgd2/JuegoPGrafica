using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Parte una malla en bloques según una cuadrícula 3D alineada al mundo.
/// A diferencia de repartir triángulos por su centro, aquí cada triángulo se RECORTA contra las
/// caras de cada celda (Sutherland–Hodgman), así un muro de 50 m hecho de 2 triángulos
/// se convierte en muchos bloques independientes que se pueden destruir por separado.
/// Conserva posiciones, normales, UV, tangentes y submallas (materiales).
/// </summary>
public static class FracturadorMallas
{
    struct V
    {
        public Vector3 pMundo;   // para recortar
        public Vector3 pLocal;   // para la malla final
        public Vector3 n;
        public Vector2 uv;
        public Vector4 t;

        public static V Lerp(V a, V b, float k)
        {
            return new V
            {
                pMundo = Vector3.Lerp(a.pMundo, b.pMundo, k),
                pLocal = Vector3.Lerp(a.pLocal, b.pLocal, k),
                n = Vector3.Lerp(a.n, b.n, k),
                uv = Vector2.Lerp(a.uv, b.uv, k),
                t = Vector4.Lerp(a.t, b.t, k),
            };
        }
    }

    class Celda
    {
        public readonly List<V> vertices = new List<V>();
        public List<int>[] triangulos;
    }

    public class Resultado
    {
        public Vector3Int celda;
        public Mesh malla;
        public Bounds limitesMundo;
    }

    /// <summary>
    /// Devuelve un bloque por cada celda (tamano.x, tamano.y, tamano.z en metros de mundo) que contenga geometría.
    /// 'origenY' alinea las bandas verticales (ej. con la altura del piso).
    /// </summary>
    public static List<Resultado> Partir(MeshFilter mf, Vector3 tamano, float origenY)
    {
        List<Resultado> salida = new List<Resultado>();
        Mesh m = mf.sharedMesh;
        if (m == null || !m.isReadable)
        {
            Debug.LogWarning($"FracturadorMallas: la malla de {mf.name} no es legible (activa Read/Write en el FBX).");
            return salida;
        }

        Transform tr = mf.transform;
        Vector3[] pos = m.vertices;
        Vector3[] nor = m.normals;
        Vector2[] uvs = m.uv;
        Vector4[] tan = m.tangents;
        bool hayN = nor != null && nor.Length == pos.Length;
        bool hayUV = uvs != null && uvs.Length == pos.Length;
        bool hayT = tan != null && tan.Length == pos.Length;

        V[] vs = new V[pos.Length];
        for (int i = 0; i < pos.Length; i++)
        {
            vs[i] = new V
            {
                pLocal = pos[i],
                pMundo = tr.TransformPoint(pos[i]),
                n = hayN ? nor[i] : Vector3.up,
                uv = hayUV ? uvs[i] : Vector2.zero,
                t = hayT ? tan[i] : new Vector4(1, 0, 0, 1),
            };
        }

        Dictionary<Vector3Int, Celda> celdas = new Dictionary<Vector3Int, Celda>();
        Vector3 origen = new Vector3(0f, origenY, 0f);
        List<V> poligono = new List<V>(12);
        List<V> temporal = new List<V>(12);

        for (int s = 0; s < m.subMeshCount; s++)
        {
            int[] tris = m.GetTriangles(s);
            for (int i = 0; i < tris.Length; i += 3)
            {
                V a = vs[tris[i]], b = vs[tris[i + 1]], c = vs[tris[i + 2]];
                Vector3 min = Vector3.Min(a.pMundo, Vector3.Min(b.pMundo, c.pMundo));
                Vector3 max = Vector3.Max(a.pMundo, Vector3.Max(b.pMundo, c.pMundo));
                Vector3Int cMin = Indice(min + Vector3.one * 0.001f, origen, tamano);
                Vector3Int cMax = Indice(max - Vector3.one * 0.001f, origen, tamano);

                for (int x = cMin.x; x <= cMax.x; x++)
                for (int y = cMin.y; y <= cMax.y; y++)
                for (int z = cMin.z; z <= cMax.z; z++)
                {
                    Vector3 lo = origen + Vector3.Scale(new Vector3(x, y, z), tamano);
                    Vector3 hi = lo + tamano;

                    poligono.Clear();
                    poligono.Add(a); poligono.Add(b); poligono.Add(c);
                    for (int eje = 0; eje < 3 && poligono.Count >= 3; eje++)
                    {
                        Recortar(poligono, temporal, eje, lo[eje], true);
                        Recortar(temporal, poligono, eje, hi[eje], false);
                    }
                    if (poligono.Count < 3) continue;

                    Vector3Int clave = new Vector3Int(x, y, z);
                    if (!celdas.TryGetValue(clave, out Celda celda))
                    {
                        celda = new Celda { triangulos = new List<int>[m.subMeshCount] };
                        for (int k = 0; k < m.subMeshCount; k++) celda.triangulos[k] = new List<int>();
                        celdas[clave] = celda;
                    }

                    int baseIdx = celda.vertices.Count;
                    celda.vertices.AddRange(poligono);
                    for (int k = 1; k < poligono.Count - 1; k++)
                    {
                        celda.triangulos[s].Add(baseIdx);
                        celda.triangulos[s].Add(baseIdx + k);
                        celda.triangulos[s].Add(baseIdx + k + 1);
                    }
                }
            }
        }

        foreach (var par in celdas)
        {
            Celda celda = par.Value;
            int n = celda.vertices.Count;
            Vector3[] p = new Vector3[n];
            Vector3[] no = new Vector3[n];
            Vector2[] uv = new Vector2[n];
            Vector4[] ta = new Vector4[n];
            Bounds bm = new Bounds(celda.vertices[0].pMundo, Vector3.zero);
            for (int i = 0; i < n; i++)
            {
                V v = celda.vertices[i];
                p[i] = v.pLocal; no[i] = v.n; uv[i] = v.uv; ta[i] = v.t;
                bm.Encapsulate(v.pMundo);
            }

            Mesh malla = new Mesh { name = $"{m.name}_bloque_{par.Key.x}_{par.Key.y}_{par.Key.z}" };
            if (n > 65000) malla.indexFormat = IndexFormat.UInt32;
            malla.vertices = p;
            if (hayN) malla.normals = no;
            if (hayUV) malla.uv = uv;
            if (hayT) malla.tangents = ta;
            malla.subMeshCount = m.subMeshCount;
            for (int s = 0; s < m.subMeshCount; s++) malla.SetTriangles(celda.triangulos[s], s);
            if (!hayN) malla.RecalculateNormals();
            malla.RecalculateBounds();

            salida.Add(new Resultado { celda = par.Key, malla = malla, limitesMundo = bm });
        }
        return salida;
    }

    public static Vector3Int Indice(Vector3 mundo, Vector3 origen, Vector3 tamano)
    {
        Vector3 r = mundo - origen;
        return new Vector3Int(
            Mathf.FloorToInt(r.x / tamano.x),
            Mathf.FloorToInt(r.y / tamano.y),
            Mathf.FloorToInt(r.z / tamano.z));
    }

    // Conserva la parte del polígono con (coordenada >= plano) si 'mayorIgual', o (<= plano) si no.
    static void Recortar(List<V> entrada, List<V> salida, int eje, float plano, bool mayorIgual)
    {
        salida.Clear();
        int n = entrada.Count;
        if (n == 0) return;
        for (int i = 0; i < n; i++)
        {
            V actual = entrada[i];
            V previo = entrada[(i + n - 1) % n];
            float da = mayorIgual ? actual.pMundo[eje] - plano : plano - actual.pMundo[eje];
            float dp = mayorIgual ? previo.pMundo[eje] - plano : plano - previo.pMundo[eje];
            bool dentroA = da >= 0f, dentroP = dp >= 0f;
            if (dentroA)
            {
                if (!dentroP) salida.Add(V.Lerp(previo, actual, dp / (dp - da)));
                salida.Add(actual);
            }
            else if (dentroP)
            {
                salida.Add(V.Lerp(previo, actual, dp / (dp - da)));
            }
        }
    }
}
