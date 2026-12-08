using System.Collections.Generic;
using System.Diagnostics;
using Unity.AI.Navigation;
using UnityEngine;
using Debug = UnityEngine.Debug;

public enum TipoMueble { Silla, Pupitre, Mesa, Estante, Objeto }

/// <summary>
/// Un mueble suelto con física (separado de la malla de mobiliario del piso).
/// Según su peso y tu fuerza (tamaño del cuerpo + habilidad Fuerza) lo puedes alzar, lanzar o solo arrastrar.
/// Las mesas y estantes nunca se lanzan: se arrastran.
/// </summary>
public class MuebleFisico : MonoBehaviour
{
    public TipoMueble Tipo;
    public bool Lanzable = true;
    public Bounds LimitesMundo
    {
        get
        {
            Collider c = GetComponent<Collider>();
            return c != null ? c.bounds : new Bounds(transform.position, Vector3.one);
        }
    }

    public static string NombreDe(TipoMueble t)
    {
        switch (t)
        {
            case TipoMueble.Silla: return "silla";
            case TipoMueble.Pupitre: return "pupitre";
            case TipoMueble.Mesa: return "mesa";
            case TipoMueble.Estante: return "estante";
            default: return "objeto";
        }
    }
}

/// <summary>
/// Separa la malla única "Px_Mobiliario_Real_CC0" de cada piso (cientos de muebles fusionados) en muebles
/// individuales con Rigidbody: une las piezas conectadas (patas + tablero…) y las que se tocan,
/// clasifica cada grupo por tamaño (silla, pupitre, mesa, estante) y le da masa y colisionador.
/// Lo que es demasiado chico o demasiado grande (filas pegadas, muebles empotrados) queda fijo.
/// </summary>
public static class MobiliarioFisico
{
    const float Soldadura = 0.002f;      // vértices a menos de 2 mm se consideran el mismo
    const float Tolerancia = 0.004f;     // piezas cuyas cajas se tocan (±4 mm) forman un mueble
    const float MinimoLado = 0.15f;      // más chico: queda fijo
    const float MaximoHorizontal = 3.2f; // más grande: queda fijo
    const float MaximoAlto = 2.4f;

    public static int Preparar(GameObject edificio)
    {
        Stopwatch reloj = Stopwatch.StartNew();
        int total = 0;
        Transform contenedor = new GameObject("Mobiliario_Fisico").transform;
        foreach (MeshFilter mf in edificio.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || !mf.name.Contains("Mobiliario_Real")) continue;
            if (!mf.sharedMesh.isReadable)
            {
                Debug.LogWarning($"MobiliarioFisico: la malla {mf.name} no es legible (Read/Write desactivado).");
                continue;
            }
            total += Separar(mf, contenedor);
        }
        Debug.Log($"FICCT: {total} muebles con física ({reloj.ElapsedMilliseconds} ms).");
        return total;
    }

    // ─────────────────────────────── Union-find ───────────────────────────────

    static int Raiz(int[] p, int i)
    {
        while (p[i] != i) { p[i] = p[p[i]]; i = p[i]; }
        return i;
    }

    static void Unir(int[] p, int a, int b)
    {
        a = Raiz(p, a); b = Raiz(p, b);
        if (a != b) p[a] = b;
    }

    static int Separar(MeshFilter mf, Transform contenedor)
    {
        Mesh malla = mf.sharedMesh;
        Transform t = mf.transform;
        Vector3[] v = malla.vertices;
        Vector3[] n = malla.normals;
        Vector2[] uv = malla.uv;
        int nv = v.Length;
        int subs = malla.subMeshCount;
        int[][] tris = new int[subs][];
        for (int s = 0; s < subs; s++) tris[s] = malla.GetTriangles(s);

        // 1) Piezas conectadas (por índices y por posición soldada).
        int[] p = new int[nv];
        for (int i = 0; i < nv; i++) p[i] = i;
        Dictionary<Vector3Int, int> porPosicion = new Dictionary<Vector3Int, int>(nv);
        float inv = 1f / Soldadura;
        for (int i = 0; i < nv; i++)
        {
            Vector3Int k = new Vector3Int(Mathf.RoundToInt(v[i].x * inv), Mathf.RoundToInt(v[i].y * inv), Mathf.RoundToInt(v[i].z * inv));
            if (porPosicion.TryGetValue(k, out int otro)) Unir(p, i, otro);
            else porPosicion[k] = i;
        }
        porPosicion = null;
        for (int s = 0; s < subs; s++)
        {
            int[] tr = tris[s];
            for (int i = 0; i < tr.Length; i += 3) { Unir(p, tr[i], tr[i + 1]); Unir(p, tr[i], tr[i + 2]); }
        }

        Dictionary<int, int> pieza = new Dictionary<int, int>();
        List<Bounds> cajas = new List<Bounds>();
        int[] piezaDe = new int[nv];
        for (int i = 0; i < nv; i++)
        {
            int r = Raiz(p, i);
            if (!pieza.TryGetValue(r, out int id))
            {
                id = cajas.Count;
                pieza[r] = id;
                cajas.Add(new Bounds(v[i], Vector3.zero));
            }
            else
            {
                Bounds b = cajas[id];
                b.Encapsulate(v[i]);
                cajas[id] = b;
            }
            piezaDe[i] = id;
        }

        // 2) Piezas cuyas cajas se tocan = un mismo mueble (rejilla espacial para no comparar todas con todas).
        int np = cajas.Count;
        int[] q = new int[np];
        for (int i = 0; i < np; i++) q[i] = i;
        const float celda = 1f;
        Dictionary<Vector3Int, List<int>> rejilla = new Dictionary<Vector3Int, List<int>>();
        for (int i = 0; i < np; i++)
        {
            Bounds b = cajas[i];
            b.Expand(Tolerancia * 2f);
            Vector3Int a = Vector3Int.FloorToInt(b.min / celda), z = Vector3Int.FloorToInt(b.max / celda);
            for (int x = a.x; x <= z.x; x++)
                for (int y = a.y; y <= z.y; y++)
                    for (int w = a.z; w <= z.z; w++)
                    {
                        Vector3Int k = new Vector3Int(x, y, w);
                        if (!rejilla.TryGetValue(k, out List<int> l)) rejilla[k] = l = new List<int>();
                        foreach (int j in l)
                        {
                            if (Raiz(q, i) == Raiz(q, j)) continue;
                            Bounds c = cajas[j];
                            c.Expand(Tolerancia * 2f);
                            if (b.Intersects(c)) Unir(q, i, j);
                        }
                        l.Add(i);
                    }
        }

        // 3) Triángulos de cada mueble.
        Dictionary<int, List<int>[]> trisMueble = new Dictionary<int, List<int>[]>();
        Dictionary<int, Bounds> cajaMueble = new Dictionary<int, Bounds>();
        for (int i = 0; i < np; i++)
        {
            int r = Raiz(q, i);
            if (cajaMueble.TryGetValue(r, out Bounds b)) { b.Encapsulate(cajas[i]); cajaMueble[r] = b; }
            else cajaMueble[r] = cajas[i];
        }
        for (int s = 0; s < subs; s++)
        {
            int[] tr = tris[s];
            for (int i = 0; i < tr.Length; i += 3)
            {
                int r = Raiz(q, piezaDe[tr[i]]);
                if (!trisMueble.TryGetValue(r, out List<int>[] lista))
                {
                    lista = new List<int>[subs];
                    trisMueble[r] = lista;
                }
                if (lista[s] == null) lista[s] = new List<int>();
                lista[s].Add(tr[i]); lista[s].Add(tr[i + 1]); lista[s].Add(tr[i + 2]);
            }
        }

        // 4) Un GameObject con física por mueble; el resto queda en la malla fija original.
        Material[] materiales = mf.GetComponent<MeshRenderer>() != null ? mf.GetComponent<MeshRenderer>().sharedMaterials : new Material[0];
        List<int>[] resto = new List<int>[subs];
        int[] mapa = new int[nv];
        for (int i = 0; i < nv; i++) mapa[i] = -1;
        int creados = 0;

        foreach (KeyValuePair<int, List<int>[]> par in trisMueble)
        {
            Bounds local = cajaMueble[par.Key];
            Bounds mundo = AMundo(t, local);
            float alto = mundo.size.y;
            float largo = Mathf.Max(mundo.size.x, mundo.size.z);
            float ancho = Mathf.Min(mundo.size.x, mundo.size.z);
            bool fijo = largo < MinimoLado || largo > MaximoHorizontal || alto > MaximoAlto || alto < 0.05f;
            if (fijo)
            {
                for (int s = 0; s < subs; s++)
                {
                    if (par.Value[s] == null) continue;
                    if (resto[s] == null) resto[s] = new List<int>();
                    resto[s].AddRange(par.Value[s]);
                }
                continue;
            }
            CrearMueble(t, mf.name, v, n, uv, par.Value, materiales, mapa, local, mundo, alto, largo, ancho, contenedor, creados);
            creados++;
        }

        // Malla fija con lo que no se separó.
        Mesh fija = new Mesh { name = malla.name + "_Fijo", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        fija.vertices = v;
        if (n != null && n.Length == nv) fija.normals = n;
        if (uv != null && uv.Length == nv) fija.uv = uv;
        fija.subMeshCount = subs;
        bool hayResto = false;
        for (int s = 0; s < subs; s++)
        {
            fija.SetTriangles(resto[s] != null ? resto[s] : new List<int>(), s, false);
            hayResto |= resto[s] != null && resto[s].Count > 0;
        }
        fija.RecalculateBounds();
        mf.sharedMesh = fija;
        MeshCollider mc = mf.GetComponent<MeshCollider>();
        if (mc != null)
        {
            if (hayResto) mc.sharedMesh = fija;
            else mc.enabled = false;
        }
        if (!hayResto)
        {
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;
        }
        return creados;
    }

    static Bounds AMundo(Transform t, Bounds b)
    {
        Bounds r = new Bounds(t.TransformPoint(b.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 esq = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            r.Encapsulate(t.TransformPoint(esq));
        }
        return r;
    }

    static void CrearMueble(Transform origen, string nombreBase, Vector3[] v, Vector3[] n, Vector2[] uv, List<int>[] trisPorSub,
        Material[] materiales, int[] mapa, Bounds local, Bounds mundo, float alto, float largo, float ancho, Transform contenedor, int indice)
    {
        // Clasificación por tamaño (en metros reales).
        TipoMueble tipo;
        float masa;
        if (alto > 1.45f) { tipo = TipoMueble.Estante; masa = 65f; }
        else if (largo < 0.75f && alto > 0.55f) { tipo = TipoMueble.Silla; masa = 6f; }
        else if (largo < 0.75f) { tipo = TipoMueble.Objeto; masa = Mathf.Clamp(largo * ancho * alto * 120f, 1f, 8f); }
        else if (largo <= 1.4f) { tipo = TipoMueble.Pupitre; masa = 14f; }
        else { tipo = TipoMueble.Mesa; masa = Mathf.Clamp(25f + largo * ancho * 10f, 30f, 60f); }

        // Pivote: centro de la base, en coordenadas locales de la malla original.
        Vector3 baseMundo = new Vector3(mundo.center.x, mundo.min.y, mundo.center.z);
        Vector3 pivote = origen.InverseTransformPoint(baseMundo);

        List<Vector3> pv = new List<Vector3>();
        List<Vector3> pn = new List<Vector3>();
        List<Vector2> puv = new List<Vector2>();
        List<int> usados = new List<int>();
        List<List<int>> subTris = new List<List<int>>();
        List<Material> subMats = new List<Material>();
        for (int s = 0; s < trisPorSub.Length; s++)
        {
            List<int> lt = trisPorSub[s];
            if (lt == null || lt.Count == 0) continue;
            List<int> nuevos = new List<int>(lt.Count);
            foreach (int idx in lt)
            {
                if (mapa[idx] < 0)
                {
                    mapa[idx] = pv.Count;
                    usados.Add(idx);
                    pv.Add(v[idx] - pivote);
                    if (n != null && n.Length == v.Length) pn.Add(n[idx]);
                    if (uv != null && uv.Length == v.Length) puv.Add(uv[idx]);
                }
                nuevos.Add(mapa[idx]);
            }
            subTris.Add(nuevos);
            subMats.Add(s < materiales.Length ? materiales[s] : (materiales.Length > 0 ? materiales[0] : null));
        }
        foreach (int idx in usados) mapa[idx] = -1;

        Mesh m = new Mesh { name = $"{nombreBase}_{indice}" };
        if (pv.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(pv);
        if (pn.Count == pv.Count) m.SetNormals(pn);
        if (puv.Count == pv.Count) m.SetUVs(0, puv);
        m.subMeshCount = subTris.Count;
        for (int s = 0; s < subTris.Count; s++) m.SetTriangles(subTris[s], s, false);
        m.RecalculateBounds();
        if (pn.Count != pv.Count) m.RecalculateNormals();

        GameObject go = new GameObject($"Mueble_{MuebleFisico.NombreDe(tipo)}_{indice}");
        go.transform.SetParent(contenedor, false);
        go.transform.SetPositionAndRotation(baseMundo, origen.rotation);
        go.transform.localScale = origen.lossyScale;
        go.AddComponent<MeshFilter>().sharedMesh = m;
        go.AddComponent<MeshRenderer>().sharedMaterials = subMats.ToArray();

        BoxCollider box = go.AddComponent<BoxCollider>();
        box.center = local.center - pivote;
        box.size = local.size;

        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = masa;
        rb.linearDamping = 0.4f;
        rb.angularDamping = 0.6f;
        rb.Sleep();

        MuebleFisico mueble = go.AddComponent<MuebleFisico>();
        mueble.Tipo = tipo;
        mueble.Lanzable = tipo == TipoMueble.Silla || tipo == TipoMueble.Pupitre || tipo == TipoMueble.Objeto;
        MuebleDestructible.Agregar(go, MuebleFisico.NombreDe(tipo));

        ObjetoLanzable lanzable = go.AddComponent<ObjetoLanzable>();
        lanzable.Configurar(MuebleFisico.NombreDe(tipo), tipo == TipoMueble.Silla ? 2.2f : 1.6f, true);
        rb.collisionDetectionMode = CollisionDetectionMode.Discrete;   // cientos de muebles: física barata

        // Tableros de aglomerado y madera: arden. Las sillas del lab y objetos chicos son de plástico.
        Combustible comb = go.AddComponent<Combustible>();
        comb.Configurar(tipo == TipoMueble.Silla || tipo == TipoMueble.Objeto ? TipoCombustible.Plastico : TipoCombustible.Madera,
            MuebleFisico.NombreDe(tipo), CoordenadasFICCT.Listo ? CoordenadasFICCT.PisoDeAltura(baseMundo.y + 0.3f) : 0);

        // No forman parte del NavMesh (se mueven); las mesas y estantes abren hueco al estar quietas.
        go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        if (tipo == TipoMueble.Mesa || tipo == TipoMueble.Estante)
        {
            UnityEngine.AI.NavMeshObstacle obs = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obs.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            obs.center = box.center;
            obs.size = box.size;
            obs.carving = true;
            obs.carveOnlyStationary = true;
        }
    }
}
