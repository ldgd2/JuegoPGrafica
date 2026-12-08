using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Abre ventanas de verdad en los muros exteriores del modelo (P1..P4_Muros): recorta un hueco en la malla
/// y su colisionador, le pone marco y un vidrio que se rompe. Desde adentro se ve el campus.
/// Se ejecuta antes de fracturar el edificio en bloques.
/// </summary>
public static class VentanasExtra
{
    const float AnchoMedio = 0.85f;     // ventana de 1,70 m
    const float Antepecho = 1.0f, Dintel = 2.45f;
    const float Paso = 4f;
    static readonly Regex muros = new Regex(@"^P([1-4])_Muros");

    struct Ventana
    {
        public int piso;
        public Bounds hueco;          // mundo (para recortar)
        public Vector3 centro;        // mundo
        public Vector3 normal;        // mundo, hacia afuera
        public Vector3 alo;           // mundo, a lo largo del muro
        public float ancho, alto, grosor; // mundo
    }

    struct Lado { public bool ejeX; public float fijo; public Vector2 afuera; public float desde, hasta; }

    public static int Abrir(GameObject edificio)
    {
        Dictionary<int, MeshFilter> porPiso = new Dictionary<int, MeshFilter>();
        foreach (MeshFilter mf in edificio.GetComponentsInChildren<MeshFilter>(true))
        {
            Match m = muros.Match(mf.gameObject.name);
            if (m.Success && mf.sharedMesh != null && mf.sharedMesh.isReadable) porPiso[int.Parse(m.Groups[1].Value)] = mf;
        }
        if (porPiso.Count == 0) return 0;
        Physics.SyncTransforms();

        const float ancho = 28.05f, largo = 49.45f;
        Lado[] lados =
        {
            new Lado { ejeX = true, fijo = -largo, afuera = new Vector2(0, -1), desde = -ancho, hasta = ancho },
            new Lado { ejeX = true, fijo = largo, afuera = new Vector2(0, 1), desde = -ancho, hasta = ancho },
            new Lado { ejeX = false, fijo = ancho, afuera = new Vector2(1, 0), desde = -largo, hasta = largo },
            new Lado { ejeX = false, fijo = -ancho, afuera = new Vector2(-1, 0), desde = -largo, hasta = largo },
        };
        float[] zPisos = { CoordenadasFICCT.PisoP1, CoordenadasFICCT.PisoP2, CoordenadasFICCT.PisoP3, CoordenadasFICCT.PisoP4 };

        Dictionary<int, List<Ventana>> ventanas = new Dictionary<int, List<Ventana>>();
        foreach (var par in porPiso)
        {
            int piso = par.Key;
            Collider colMuro = par.Value.GetComponent<Collider>();
            if (colMuro == null) continue;
            float z = zPisos[piso - 1];
            List<Ventana> lista = new List<Ventana>();
            foreach (Lado l in lados)
            {
                for (float t = l.desde + 3f; t <= l.hasta - 3f; t += Paso)
                {
                    if (Buscar(l, t, z, colMuro, out Ventana v)) { v.piso = piso; lista.Add(v); }
                }
            }
            ventanas[piso] = lista;
        }

        Transform raiz = new GameObject("Ventanas_Extra").transform;
        raiz.SetParent(edificio.transform, true);
        Material vidrio = BuscarMaterial(edificio, "Cristal");
        Material marco = BuscarMaterial(edificio, "AluminioOscuro");
        int total = 0;
        foreach (var par in ventanas)
        {
            if (par.Value.Count == 0) continue;
            MeshFilter mf = porPiso[par.Key];
            List<Bounds> huecos = par.Value.ConvertAll(v => v.hueco);
            Recortar(mf, huecos);
            Material pared = mf.GetComponent<MeshRenderer>().sharedMaterial;
            foreach (Ventana v in par.Value)
            {
                Construir(raiz, v, vidrio, marco, pared);
                total++;
            }
        }
        Physics.SyncTransforms();
        return total;
    }

    static Material BuscarMaterial(GameObject edificio, string contiene)
    {
        foreach (Renderer r in edificio.GetComponentsInChildren<Renderer>(true))
            foreach (Material m in r.sharedMaterials)
                if (m != null && m.name.Contains(contiene)) return m;
        return null;
    }

    static Vector3 P(Lado l, float t, float haciaAfuera, float z)
    {
        float x = l.ejeX ? t : l.fijo + l.afuera.x * haciaAfuera;
        float y = l.ejeX ? l.fijo + l.afuera.y * haciaAfuera : t;
        return CoordenadasFICCT.B(x, y, z);
    }

    /// <summary>¿Hay un muro exterior liso del modelo en este tramo, sin otro muro que llegue por dentro?</summary>
    static bool Buscar(Lado l, float t, float z, Collider muro, out Ventana v)
    {
        v = default;
        Vector3 hacia = CoordenadasFICCT.Direccion(-l.afuera.x, -l.afuera.y, 0f);
        float e = CoordenadasFICCT.Escala;
        float? profundidad = null;
        // El muro tiene que estar en las 4 esquinas y en el centro, a la misma profundidad
        foreach (float dt in new[] { 0f, -AnchoMedio - 0.1f, AnchoMedio + 0.1f })
            foreach (float h in new[] { Antepecho - 0.1f, (Antepecho + Dintel) * 0.5f, Dintel + 0.15f })
            {
                Vector3 desde = P(l, t + dt, 3f, z + h);
                if (!Physics.Raycast(desde, hacia, out RaycastHit hit, 5f * e, ~0, QueryTriggerInteraction.Ignore)) return false;
                if (hit.collider != muro) return false;
                if (profundidad == null) profundidad = hit.distance;
                else if (Mathf.Abs(hit.distance - profundidad.Value) > 0.08f * e) return false;
            }

        // Cara interior (grosor del muro)
        Vector3 exterior = P(l, t, 3f, z + 1.7f) + hacia * profundidad.Value;
        Vector3 adentro = exterior + hacia * 1.0f * e;
        if (!Physics.Raycast(adentro, -hacia, out RaycastHit cara, 1.0f * e, ~0, QueryTriggerInteraction.Ignore) || cara.collider != muro) return false;
        float grosor = 1.0f * e - cara.distance;
        if (grosor < 0.05f * e || grosor > 0.55f * e) return false;

        // Nada pegado por dentro: ni otro muro que llegue al exterior, ni algo justo delante
        Vector3 alo = CoordenadasFICCT.Direccion(l.ejeX ? 1f : 0f, l.ejeX ? 0f : 1f, 0f);
        Vector3 dentro = exterior + hacia * (grosor + 0.25f * e);
        if (Physics.Raycast(dentro - alo * (AnchoMedio + 0.3f) * e, alo, 2f * (AnchoMedio + 0.3f) * e, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (Physics.Raycast(dentro, hacia, 0.6f * e, ~0, QueryTriggerInteraction.Ignore)) return false;

        Vector3 normal = -hacia;
        Vector3 centro = exterior + hacia * (grosor * 0.5f);
        centro.y = CoordenadasFICCT.B(0f, 0f, z + (Antepecho + Dintel) * 0.5f).y;
        float anchoM = 2f * AnchoMedio * e, altoM = (Dintel - Antepecho) * e;
        Vector3 arriba = Vector3.up;
        Vector3 tam = new Vector3(Mathf.Abs(alo.x) * anchoM + Mathf.Abs(normal.x) * (grosor + 0.2f * e),
                                  altoM,
                                  Mathf.Abs(alo.z) * anchoM + Mathf.Abs(normal.z) * (grosor + 0.2f * e));
        v = new Ventana { hueco = new Bounds(centro, tam), centro = centro, normal = normal, alo = alo, ancho = anchoM, alto = altoM, grosor = grosor };
        return true;
    }

    // ─────────────────────────────── Recorte de la malla ───────────────────────────────

    struct Vert { public Vector3 p, n; public Vector2 uv; }

    static Vert Lerp(Vert a, Vert b, float t) => new Vert
    {
        p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t).normalized, uv = Vector2.Lerp(a.uv, b.uv, t)
    };

    /// <summary>Corta un polígono por un plano (eje, valor): devuelve la parte menor y la mayor.</summary>
    static void Dividir(List<Vert> poly, int eje, float valor, List<Vert> menor, List<Vert> mayor)
    {
        for (int i = 0; i < poly.Count; i++)
        {
            Vert a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = a.p[eje] - valor, db = b.p[eje] - valor;
            if (da <= 0f) menor.Add(a);
            if (da >= 0f) mayor.Add(a);
            if ((da < 0f && db > 0f) || (da > 0f && db < 0f))
            {
                Vert c = Lerp(a, b, da / (da - db));
                menor.Add(c);
                mayor.Add(c);
            }
        }
    }

    /// <summary>Lo que queda del polígono FUERA de la caja (lista de polígonos).</summary>
    static List<List<Vert>> Restar(List<Vert> poly, Bounds caja)
    {
        List<List<Vert>> fuera = new List<List<Vert>>();
        List<Vert> resto = poly;
        for (int eje = 0; eje < 3 && resto.Count >= 3; eje++)
        {
            List<Vert> menor = new List<Vert>(), mayor = new List<Vert>();
            Dividir(resto, eje, caja.min[eje], menor, mayor);
            if (menor.Count >= 3) fuera.Add(menor);
            resto = mayor;
            if (resto.Count < 3) break;
            menor = new List<Vert>(); mayor = new List<Vert>();
            Dividir(resto, eje, caja.max[eje], menor, mayor);
            if (mayor.Count >= 3) fuera.Add(mayor);
            resto = menor;
        }
        return fuera;   // lo que quedó en "resto" estaba dentro: se descarta
    }

    static void Recortar(MeshFilter mf, List<Bounds> huecos)
    {
        Mesh m = mf.sharedMesh;
        Matrix4x4 aMundo = mf.transform.localToWorldMatrix, aLocal = mf.transform.worldToLocalMatrix;
        Vector3[] v = m.vertices;
        Vector3[] n = m.normals;
        Vector2[] uv = m.uv;
        bool hayN = n != null && n.Length == v.Length, hayUV = uv != null && uv.Length == v.Length;
        Vector3[] w = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++) w[i] = aMundo.MultiplyPoint3x4(v[i]);

        List<Vector3> nv = new List<Vector3>(v);
        List<Vector3> nn = hayN ? new List<Vector3>(n) : null;
        List<Vector2> nuv = hayUV ? new List<Vector2>(uv) : null;
        List<int>[] subs = new List<int>[m.subMeshCount];
        int cortados = 0;
        for (int s = 0; s < m.subMeshCount; s++)
        {
            int[] t = m.GetTriangles(s);
            subs[s] = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3)
            {
                Bounds bt = new Bounds(w[t[i]], Vector3.zero);
                bt.Encapsulate(w[t[i + 1]]); bt.Encapsulate(w[t[i + 2]]);
                List<List<Vert>> polis = null;
                foreach (Bounds h in huecos)
                {
                    if (!h.Intersects(bt)) continue;
                    if (polis == null)
                    {
                        polis = new List<List<Vert>> { new List<Vert>() };
                        for (int k = 0; k < 3; k++)
                        {
                            int idx = t[i + k];
                            polis[0].Add(new Vert { p = w[idx], n = hayN ? aMundo.MultiplyVector(n[idx]).normalized : Vector3.up, uv = hayUV ? uv[idx] : Vector2.zero });
                        }
                    }
                    List<List<Vert>> sig = new List<List<Vert>>();
                    foreach (List<Vert> p in polis) sig.AddRange(Restar(p, h));
                    polis = sig;
                }
                if (polis == null)
                {
                    subs[s].Add(t[i]); subs[s].Add(t[i + 1]); subs[s].Add(t[i + 2]);
                    continue;
                }
                cortados++;
                foreach (List<Vert> p in polis)
                {
                    int b0 = nv.Count;
                    foreach (Vert q in p)
                    {
                        nv.Add(aLocal.MultiplyPoint3x4(q.p));
                        if (hayN) nn.Add(aLocal.MultiplyVector(q.n).normalized);
                        if (hayUV) nuv.Add(q.uv);
                    }
                    for (int k = 1; k + 1 < p.Count; k++) { subs[s].Add(b0); subs[s].Add(b0 + k); subs[s].Add(b0 + k + 1); }
                }
            }
        }
        if (cortados == 0) return;
        Mesh nueva = new Mesh { name = m.name + "_ConVentanas", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        nueva.SetVertices(nv);
        if (hayN) nueva.SetNormals(nn);
        if (hayUV) nueva.SetUVs(0, nuv);
        nueva.subMeshCount = subs.Length;
        for (int s = 0; s < subs.Length; s++) nueva.SetTriangles(subs[s], s);
        if (!hayN) nueva.RecalculateNormals();
        nueva.RecalculateBounds();
        mf.sharedMesh = nueva;
        MeshCollider mc = mf.GetComponent<MeshCollider>();
        if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = nueva; }
    }

    // ─────────────────────────────── Marco y vidrio ───────────────────────────────

    static void Construir(Transform raiz, Ventana v, Material vidrio, Material marco, Material pared)
    {
        Quaternion rot = Quaternion.LookRotation(v.normal, Vector3.up);   // x = a lo largo, z = hacia afuera
        float e = CoordenadasFICCT.Escala;
        float g = v.grosor;
        float borde = 0.06f * e;
        // Jambas, alféizar y dintel cubren el canto del hueco
        Cubo(raiz, "Ventana_Jamba", v.centro - v.alo * (v.ancho * 0.5f - borde * 0.5f), rot, new Vector3(borde, v.alto, g), pared);
        Cubo(raiz, "Ventana_Jamba", v.centro + v.alo * (v.ancho * 0.5f - borde * 0.5f), rot, new Vector3(borde, v.alto, g), pared);
        Cubo(raiz, "Ventana_Alfeizar", v.centro + Vector3.down * (v.alto * 0.5f - borde * 0.5f) + v.normal * 0.04f * e, rot, new Vector3(v.ancho, borde, g + 0.08f * e), pared);
        Cubo(raiz, "Ventana_Dintel", v.centro + Vector3.up * (v.alto * 0.5f - borde * 0.5f), rot, new Vector3(v.ancho, borde, g), pared);
        // Marco de aluminio con un parante al medio
        float m = 0.045f * e;
        Cubo(raiz, "Ventana_Marco", v.centro, rot, new Vector3(m, v.alto - 2f * borde, 0.07f * e), marco);
        Cubo(raiz, "Ventana_Marco", v.centro + Vector3.up * (v.alto * 0.5f - borde - m * 0.5f), rot, new Vector3(v.ancho - 2f * borde, m, 0.07f * e), marco);
        Cubo(raiz, "Ventana_Marco", v.centro - Vector3.up * (v.alto * 0.5f - borde - m * 0.5f), rot, new Vector3(v.ancho - 2f * borde, m, 0.07f * e), marco);

        GameObject cristal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cristal.name = "Vidrio_Ventana";
        cristal.transform.SetParent(raiz, true);
        cristal.transform.SetPositionAndRotation(v.centro, rot);
        cristal.transform.localScale = new Vector3(v.ancho - 2f * borde, v.alto - 2f * borde, 0.03f * e);
        if (vidrio != null) cristal.GetComponent<Renderer>().sharedMaterial = vidrio;
        cristal.AddComponent<VidrioFachada>();
    }

    static void Cubo(Transform raiz, string nombre, Vector3 pos, Quaternion rot, Vector3 tam, Material mat)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(g.GetComponent<Collider>());
        g.name = nombre;
        g.transform.SetParent(raiz, true);
        g.transform.SetPositionAndRotation(pos, rot);
        g.transform.localScale = tam;
        if (mat != null) g.GetComponent<Renderer>().sharedMaterial = mat;
    }
}
