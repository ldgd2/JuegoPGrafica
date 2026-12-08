using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Recorre cada piso en una grilla de 0,5 m buscando bordes por donde uno se puede caer (piso que termina en
/// un vacío) sin pared ni baranda. Los del perímetro se cierran con un ventanal (vidrio rompible sobre un
/// antepecho); los interiores (huecos, dobles alturas) con una baranda de vidrio y pasamanos.
/// Las escaleras ya tienen sus barandas (<see cref="BarandasSeguridadFICCT"/>).
/// </summary>
public static class CerramientoBordes
{
    const float Celda = 0.5f;
    const float X0 = -29f, X1 = 29f, Y0 = -50.5f, Y1 = 50.5f;
    static readonly Rect escPrincipal = Rect.MinMaxRect(-26.6f, -44.9f, -2.4f, -27.0f);
    static readonly Rect escEmergencia = Rect.MinMaxRect(15.1f, 17.9f, 27.3f, 35.7f);

    struct Borde { public int piso; public int dir; public float linea; public float a0, a1; public float z; }

    public static int Cerrar(GameObject edificio)
    {
        if (!CoordenadasFICCT.Listo) return 0;
        Physics.SyncTransforms();
        float e = CoordenadasFICCT.Escala;
        float[] zPisos = { CoordenadasFICCT.PisoP1, CoordenadasFICCT.PisoP2, CoordenadasFICCT.PisoP3, CoordenadasFICCT.PisoP4 };
        int nx = Mathf.CeilToInt((X1 - X0) / Celda), ny = Mathf.CeilToInt((Y1 - Y0) / Celda);
        List<Borde> bordes = new List<Borde>();

        for (int p = 1; p < 4; p++)   // la planta baja no tiene vacíos hacia afuera
        {
            float zp = zPisos[p];
            float[,] alto = new float[nx, ny];
            bool[,] piso = new bool[nx, ny];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    Vector2 c = Centro(i, j);
                    if (escPrincipal.Contains(c) || escEmergencia.Contains(c)) continue;
                    if (Suelo(c, zp + 1.6f, 2.3f, out float h) && h > zp - 0.4f && h < zp + 0.8f) { piso[i, j] = true; alto[i, j] = h; }
                }

            // Bordes: celda con piso → vecina sin piso (o mucho más abajo), sin nada en medio
            int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    if (!piso[i, j]) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int a = i + dx[d], b = j + dy[d];
                        if (a >= 0 && a < nx && b >= 0 && b < ny && piso[a, b]) continue;
                        Vector2 c = Centro(i, j), vc = Centro(a, b);
                        if (escPrincipal.Contains(vc) || escEmergencia.Contains(vc)) continue;
                        float h = alto[i, j];
                        // ¿hay algo donde pisar del otro lado (escalón, rampa)?
                        if (Suelo(vc, h + 1.0f, 2.2f, out float hv) && hv > h - 1.2f) continue;
                        // ¿hay pared/baranda en medio?
                        if (Tapado(c, vc, h + 0.45f) || Tapado(c, vc, h + 1.0f)) continue;
                        float linea = d < 2 ? (c.x + vc.x) * 0.5f : (c.y + vc.y) * 0.5f;
                        float t = d < 2 ? c.y : c.x;
                        bordes.Add(new Borde { piso = p + 1, dir = d, linea = linea, a0 = t - Celda * 0.5f, a1 = t + Celda * 0.5f, z = h });
                    }
                }
        }

        // Unir tramos contiguos
        bordes.Sort((u, v) =>
        {
            int c = u.piso.CompareTo(v.piso); if (c != 0) return c;
            c = u.dir.CompareTo(v.dir); if (c != 0) return c;
            c = u.linea.CompareTo(v.linea); if (c != 0) return c;
            return u.a0.CompareTo(v.a0);
        });
        List<Borde> tramos = new List<Borde>();
        foreach (Borde b in bordes)
        {
            if (tramos.Count > 0)
            {
                Borde u = tramos[tramos.Count - 1];
                if (u.piso == b.piso && u.dir == b.dir && Mathf.Abs(u.linea - b.linea) < 0.01f && b.a0 <= u.a1 + 0.01f)
                {
                    u.a1 = Mathf.Max(u.a1, b.a1);
                    u.z = Mathf.Min(u.z, b.z);
                    tramos[tramos.Count - 1] = u;
                    continue;
                }
            }
            tramos.Add(b);
        }

        Transform raiz = new GameObject("Cerramiento_Bordes").transform;
        raiz.SetParent(edificio.transform, true);
        Material vidrio = Buscar(edificio, "Cristal"), metal = Buscar(edificio, "AceroInoxidable"), muro = Buscar(edificio, "Fachada") ?? Buscar(edificio, "ParedInterior");
        int n = 0;
        foreach (Borde b in tramos)
        {
            if (b.a1 - b.a0 < 0.4f) continue;   // un borde suelto de 1 celda suele ser ruido
            bool exterior = b.dir < 2 ? Mathf.Abs(b.linea) > 26.8f : Mathf.Abs(b.linea) > 48.2f;
            if (exterior) Ventanal(raiz, b, vidrio, metal, muro, e);
            else Baranda(raiz, b, vidrio, metal, e);
            n++;
        }
        Physics.SyncTransforms();
        return n;
    }

    static Vector2 Centro(int i, int j) => new Vector2(X0 + (i + 0.5f) * Celda, Y0 + (j + 0.5f) * Celda);

    static bool Solido(Collider c) => c != null && !c.isTrigger && c.attachedRigidbody == null && !(c is CharacterController);

    static readonly RaycastHit[] golpes = new RaycastHit[12];

    static bool Suelo(Vector2 b, float zDesde, float largo, out float h)
    {
        h = 0f;
        float e = CoordenadasFICCT.Escala;
        Vector3 o = CoordenadasFICCT.B(b.x, b.y, zDesde);
        int n = Physics.RaycastNonAlloc(o, Vector3.down, golpes, largo * e, ~0, QueryTriggerInteraction.Ignore);
        float mejor = float.MaxValue;
        for (int k = 0; k < n; k++)
        {
            if (!Solido(golpes[k].collider) || golpes[k].normal.y < 0.6f) continue;
            if (golpes[k].distance < mejor) { mejor = golpes[k].distance; h = zDesde - golpes[k].distance / e; }
        }
        return mejor < float.MaxValue;
    }

    static bool Tapado(Vector2 a, Vector2 b, float z)
    {
        Vector3 pa = CoordenadasFICCT.B(a.x, a.y, z), pb = CoordenadasFICCT.B(b.x, b.y, z);
        Vector3 d = pb - pa;
        int n = Physics.RaycastNonAlloc(pa, d.normalized, golpes, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++) if (Solido(golpes[k].collider)) return true;
        n = Physics.RaycastNonAlloc(pb, -d.normalized, golpes, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++) if (Solido(golpes[k].collider)) return true;
        return false;
    }

    static Material Buscar(GameObject edificio, string contiene)
    {
        foreach (Renderer r in edificio.GetComponentsInChildren<Renderer>(true))
            foreach (Material m in r.sharedMaterials)
                if (m != null && m.name.Contains(contiene)) return m;
        return null;
    }

    /// <summary>Caja en coordenadas de Blender sobre la línea del borde.</summary>
    static GameObject Pieza(Transform raiz, string nombre, Borde b, float grosor, float z0, float z1, float desplazar, Material mat, bool colision)
    {
        float largo = b.a1 - b.a0, medio = (b.a0 + b.a1) * 0.5f;
        float lx = b.dir < 2 ? grosor : largo, ly = b.dir < 2 ? largo : grosor;
        float cx = b.dir < 2 ? b.linea + desplazar : medio, cy = b.dir < 2 ? medio : b.linea + desplazar;
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = nombre;
        g.transform.SetParent(raiz, true);
        g.transform.position = CoordenadasFICCT.B(cx, cy, (z0 + z1) * 0.5f);
        // ejes locales: x = X de Blender, y = Z (arriba), z = Y
        g.transform.rotation = Quaternion.LookRotation(CoordenadasFICCT.Direccion(0f, 1f, 0f), CoordenadasFICCT.Direccion(0f, 0f, 1f));
        float e = CoordenadasFICCT.Escala;
        g.transform.localScale = new Vector3(lx, z1 - z0, ly) * e;
        if (mat != null) g.GetComponent<Renderer>().sharedMaterial = mat;
        if (!colision) Object.Destroy(g.GetComponent<Collider>());
        return g;
    }

    static void Ventanal(Transform raiz, Borde b, Material vidrio, Material metal, Material muro, float e)
    {
        float techo = b.z + 3.4f;
        Pieza(raiz, "Cerramiento_Antepecho", b, 0.2f, b.z, b.z + 0.9f, 0f, muro, true);
        GameObject v = Pieza(raiz, "Vidrio_Cerramiento", b, 0.03f, b.z + 0.9f, techo - 0.25f, 0f, vidrio, true);
        v.AddComponent<VidrioFachada>();
        Pieza(raiz, "Cerramiento_Dintel", b, 0.2f, techo - 0.25f, techo, 0f, muro, true);
        // parantes cada ~1,5 m
        for (float t = b.a0; t <= b.a1 + 0.01f; t += Mathf.Max(0.5f, (b.a1 - b.a0) / Mathf.Max(1, Mathf.RoundToInt((b.a1 - b.a0) / 1.5f))))
        {
            Borde p = b; p.a0 = t - 0.03f; p.a1 = t + 0.03f;
            Pieza(raiz, "Cerramiento_Parante", p, 0.07f, b.z + 0.9f, techo - 0.25f, 0f, metal, false);
        }
    }

    static void Baranda(Transform raiz, Borde b, Material vidrio, Material metal, float e)
    {
        Pieza(raiz, "Baranda_Vidrio", b, 0.025f, b.z + 0.05f, b.z + 1.05f, 0f, vidrio, true);
        Pieza(raiz, "Baranda_Pasamanos", b, 0.06f, b.z + 1.05f, b.z + 1.11f, 0f, metal, true);
        // invisible más alta: nadie salta por encima
        GameObject inv = Pieza(raiz, "Baranda_Seguridad", b, 0.05f, b.z + 1.11f, b.z + 2.2f, 0f, null, true);
        inv.GetComponent<Renderer>().enabled = false;
    }
}
