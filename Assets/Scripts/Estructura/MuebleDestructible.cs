using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cualquier mueble u objeto del edificio se puede romper: sillas, mesas, pupitres, casilleros, estantes,
/// basureros, pantallas… Se rompe a golpes de tubo, con explosiones, al chocar fuerte (si lo lanzas o se cae)
/// o cuando el fuego lo consume. Al romperse se parte en pedazos reales de su propia malla, con física.
/// </summary>
public class MuebleDestructible : MonoBehaviour, IDanable
{
    public string Nombre = "mueble";
    float vida, vidaMaxima;
    bool roto;
    Rigidbody rb;

    public float VidaActual => vida;
    public float VidaMaxima => vidaMaxima;
    public bool EstaVivo => !roto;

    /// <summary>Lo vuelve destructible; la resistencia sale de su tamaño y peso si no se indica.</summary>
    public static MuebleDestructible Agregar(GameObject go, string nombre, float resistencia = -1f)
    {
        MuebleDestructible m = go.GetComponent<MuebleDestructible>();
        if (m == null) m = go.AddComponent<MuebleDestructible>();
        m.Nombre = nombre;
        if (resistencia <= 0f)
        {
            Rigidbody rb = go.GetComponent<Rigidbody>();
            Bounds b = Limites(go);
            float volumen = b.size.x * b.size.y * b.size.z;
            resistencia = Mathf.Clamp(25f + (rb != null ? rb.mass * 1.1f : 0f) + volumen * 30f, 30f, 260f);
        }
        m.vida = m.vidaMaxima = resistencia;
        return m;
    }

    void Awake() => rb = GetComponent<Rigidbody>();

    public void RecibirDano(InfoDano info)
    {
        if (roto) return;
        float f;
        switch (info.Tipo)
        {
            case TipoDano.Contundente: f = 1f; break;
            case TipoDano.Derrumbe: f = 1.2f; break;
            case TipoDano.Fuego: f = 0.25f; break;
            case TipoDano.Electrico: f = 0.2f; break;
            default: f = 0f; break;
        }
        vida -= info.Cantidad * f;
        if (vida <= 0f) Romper(info.DireccionImpacto, info.PuntoImpacto);
    }

    public void Prender(float duracion = -1f, float danoQuemaduraPorSegundo = -1f) { }

    void OnCollisionEnter(Collision c)
    {
        if (roto) return;
        float v = c.relativeVelocity.magnitude;
        if (v < 5.5f) return;
        // Un golpe muy fuerte (lo lanzaste, se cayó de alto, le cayó algo encima) lo daña.
        float masa = rb != null ? rb.mass : 20f;
        Rigidbody otro = c.rigidbody;
        float golpe = (v - 5f) * Mathf.Min(masa, otro != null ? otro.mass + masa : masa) * 0.35f;
        RecibirDano(new InfoDano(golpe, TipoDano.Contundente, c.gameObject, false,
            c.contactCount > 0 ? c.GetContact(0).point : transform.position, -c.relativeVelocity.normalized));
    }

    /// <summary>El fuego lo consumió: se desarma.</summary>
    public void Consumido() => Romper(Vector3.down, transform.position);

    public void Romper(Vector3 direccion, Vector3 punto)
    {
        if (roto) return;
        roto = true;
        Bounds b = Limites(gameObject);
        if (punto == Vector3.zero) punto = b.center;
        Vector3 vel = rb != null && !rb.isKinematic ? rb.linearVelocity : Vector3.zero;
        float masa = rb != null ? rb.mass : Mathf.Clamp(b.size.x * b.size.y * b.size.z * 120f, 2f, 80f);
        int piezas = Fragmentador.Partir(gameObject, Nombre, masa, vel, punto, direccion);
        EfectosEstructura.SonidoGolpe(b.center, 0.6f);
        EfectosEstructura.Polvo(b.center, 0.6f);
        if (piezas > 0) Destroy(gameObject);
    }

    public static Bounds Limites(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.5f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}

/// <summary>
/// Parte las mallas de un objeto en pedazos con física: cada parte conectada (pata, tablero, puerta del casillero)
/// sale como un pedazo; las cajas grandes (el cuerpo de un casillero, el tablero de una mesa) se parten en bloques macizos.
/// </summary>
public static class Fragmentador
{
    const int MaximoPedazos = 400;
    const float LadoBloque = 0.45f;
    static readonly Queue<GameObject> pedazos = new Queue<GameObject>();

    static int Raiz(int[] p, int i) { while (p[i] != i) { p[i] = p[p[i]]; i = p[i]; } return i; }

    struct Pieza { public Mesh malla; public Material[] mats; public Vector3 centro; }

    public static int Partir(GameObject go, string nombre, float masaTotal, Vector3 velocidad, Vector3 punto, Vector3 direccion)
    {
        List<Pieza> piezas = new List<Pieza>();
        List<(Vector3 centro, Vector3 tam, Quaternion rot, Material mat)> bloques = new List<(Vector3, Vector3, Quaternion, Material)>();
        Bounds bTotal = MuebleDestructible.Limites(go);
        Vector3 corte = Vector3.Lerp(bTotal.center, bTotal.ClosestPoint(punto), 0.4f);

        foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
        {
            Mesh m = mf.sharedMesh;
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (m == null || mr == null || !mr.enabled || !m.isReadable) continue;
            Matrix4x4 aMundo = mf.transform.localToWorldMatrix;
            Vector3[] v = m.vertices;
            Vector3[] n = m.normals;
            Vector2[] uv = m.uv;
            Material[] mats = mr.sharedMaterials;

            // 1) Partes conectadas (soldando vértices en la misma posición)
            int[] padre = new int[v.Length];
            for (int i = 0; i < padre.Length; i++) padre[i] = i;
            Dictionary<Vector3Int, int> soldar = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                Vector3Int k = Vector3Int.RoundToInt(v[i] * 1000f);
                if (soldar.TryGetValue(k, out int j)) padre[Raiz(padre, i)] = Raiz(padre, j); else soldar[k] = i;
            }
            int[][] tris = new int[m.subMeshCount][];
            for (int s = 0; s < m.subMeshCount; s++)
            {
                tris[s] = m.GetTriangles(s);
                for (int i = 0; i < tris[s].Length; i += 3)
                {
                    int a = Raiz(padre, tris[s][i]);
                    padre[Raiz(padre, tris[s][i + 1])] = a;
                    padre[Raiz(padre, tris[s][i + 2])] = a;
                }
            }

            // 2) Triángulos por parte
            Dictionary<int, List<(int s, int i)>> partes = new Dictionary<int, List<(int, int)>>();
            for (int s = 0; s < tris.Length; s++)
                for (int i = 0; i < tris[s].Length; i += 3)
                {
                    int r = Raiz(padre, tris[s][i]);
                    if (!partes.TryGetValue(r, out var l)) partes[r] = l = new List<(int, int)>();
                    l.Add((s, i));
                }

            // 3) Cada parte: si es una caja grande, bloques macizos; si no, va al grupo de su octante
            Dictionary<int, List<(int s, int i)>> porOct = new Dictionary<int, List<(int, int)>>();
            foreach (var parte in partes.Values)
            {
                HashSet<int> verts = new HashSet<int>();
                Bounds lb = new Bounds(v[tris[parte[0].s][parte[0].i]], Vector3.zero);
                foreach (var (s, i) in parte)
                    for (int k = 0; k < 3; k++) { int idx = tris[s][i + k]; verts.Add(idx); lb.Encapsulate(v[idx]); }
                Vector3 escala = mf.transform.lossyScale;
                Vector3 tamMundo = Vector3.Scale(lb.size, escala);
                bool caja = verts.Count <= 24 && parte.Count == 12;
                float mayor = Mathf.Max(tamMundo.x, Mathf.Max(tamMundo.y, tamMundo.z));
                if (caja && mayor > LadoBloque * 1.3f)
                {
                    int nx = Mathf.Clamp(Mathf.RoundToInt(tamMundo.x / LadoBloque), 1, 4);
                    int ny = Mathf.Clamp(Mathf.RoundToInt(tamMundo.y / LadoBloque), 1, 4);
                    int nz = Mathf.Clamp(Mathf.RoundToInt(tamMundo.z / LadoBloque), 1, 4);
                    Material mat = mats.Length > parte[0].s ? mats[parte[0].s] : (mats.Length > 0 ? mats[0] : null);
                    Vector3 paso = new Vector3(lb.size.x / nx, lb.size.y / ny, lb.size.z / nz);
                    for (int a = 0; a < nx; a++)
                        for (int b = 0; b < ny; b++)
                            for (int c = 0; c < nz; c++)
                            {
                                Vector3 local = lb.min + Vector3.Scale(paso, new Vector3(a + 0.5f, b + 0.5f, c + 0.5f));
                                bloques.Add((aMundo.MultiplyPoint3x4(local), Vector3.Scale(paso, escala) * 0.97f, mf.transform.rotation, mat));
                            }
                    continue;
                }
                Vector3 cen = aMundo.MultiplyPoint3x4(lb.center) - corte;
                int oct = (cen.x > 0 ? 1 : 0) | (cen.y > 0 ? 2 : 0) | (cen.z > 0 ? 4 : 0);
                if (!porOct.TryGetValue(oct, out var lo)) porOct[oct] = lo = new List<(int, int)>();
                lo.AddRange(parte);
            }

            foreach (var lista in porOct.Values)
            {
                Dictionary<int, int> mapa = new Dictionary<int, int>();
                List<Vector3> vs = new List<Vector3>();
                List<Vector3> ns = new List<Vector3>();
                List<Vector2> uvs = new List<Vector2>();
                List<int>[] sub = new List<int>[tris.Length];
                for (int s = 0; s < sub.Length; s++) sub[s] = new List<int>();
                Vector3 suma = Vector3.zero;
                foreach (var (s, i) in lista)
                    for (int k = 0; k < 3; k++)
                    {
                        int idx = tris[s][i + k];
                        if (!mapa.TryGetValue(idx, out int nuevo))
                        {
                            nuevo = vs.Count;
                            mapa[idx] = nuevo;
                            Vector3 wp = aMundo.MultiplyPoint3x4(v[idx]);
                            vs.Add(wp);
                            suma += wp;
                            ns.Add(n != null && n.Length == v.Length ? aMundo.MultiplyVector(n[idx]).normalized : Vector3.up);
                            uvs.Add(uv != null && uv.Length == v.Length ? uv[idx] : Vector2.zero);
                        }
                        sub[s].Add(nuevo);
                    }
                if (vs.Count < 3) continue;
                Vector3 centro = suma / vs.Count;
                for (int i = 0; i < vs.Count; i++) vs[i] -= centro;
                Mesh trozo = new Mesh { name = nombre + "_Pedazo" };
                if (vs.Count > 65000) trozo.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                trozo.SetVertices(vs);
                trozo.SetNormals(ns);
                trozo.SetUVs(0, uvs);
                trozo.subMeshCount = sub.Length;
                for (int s = 0; s < sub.Length; s++) trozo.SetTriangles(sub[s], s);
                trozo.RecalculateBounds();
                piezas.Add(new Pieza { malla = trozo, mats = mats, centro = centro });
            }
        }
        int total = piezas.Count + bloques.Count;
        if (total == 0) return 0;

        float masa = Mathf.Max(0.3f, masaTotal / total);
        Vector3 empuje = direccion.sqrMagnitude > 0.01f ? direccion.normalized : Vector3.zero;
        foreach (Pieza t in piezas)
        {
            GameObject p = new GameObject("Pedazo_" + nombre);
            p.transform.position = t.centro;
            p.AddComponent<MeshFilter>().sharedMesh = t.malla;
            p.AddComponent<MeshRenderer>().sharedMaterials = t.mats;
            BoxCollider bc = p.AddComponent<BoxCollider>();
            bc.center = t.malla.bounds.center;
            bc.size = Vector3.Max(t.malla.bounds.size, Vector3.one * 0.04f);
            Lanzar(p, nombre, masa, velocidad, t.centro - corte, empuje);
        }
        foreach (var b in bloques)
        {
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cube);
            p.name = "Pedazo_" + nombre;
            p.transform.SetPositionAndRotation(b.centro, b.rot);
            p.transform.localScale = Vector3.Max(b.tam, Vector3.one * 0.02f);
            if (b.mat != null) p.GetComponent<Renderer>().sharedMaterial = b.mat;
            Lanzar(p, nombre, masa, velocidad, b.centro - corte, empuje);
        }
        while (pedazos.Count > MaximoPedazos)
        {
            GameObject viejo = pedazos.Dequeue();
            if (viejo != null) Object.Destroy(viejo);
        }
        return total;
    }

    static void Lanzar(GameObject p, string nombre, float masa, Vector3 velocidad, Vector3 desdeCorte, Vector3 empuje)
    {
        Rigidbody rb = p.AddComponent<Rigidbody>();
        rb.mass = masa;
        rb.linearVelocity = velocidad + desdeCorte.normalized * Random.Range(0.6f, 2f) + empuje * Random.Range(0.5f, 2.5f);
        rb.angularVelocity = Random.insideUnitSphere * 4f;
        ObjetoLanzable o = p.AddComponent<ObjetoLanzable>();
        o.Configurar("pedazo de " + nombre, 1.1f, false);
        rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
        pedazos.Enqueue(p);
    }
}
