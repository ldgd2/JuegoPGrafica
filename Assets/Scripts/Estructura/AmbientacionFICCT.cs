using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// ─────────────────────────────── Datos (Resources/FICCT/ambientacion.json) ───────────────────────────────
// Generados fuera de Unity a partir de los planos reales del modelo (coordenadas de Blender: x, y en planta, z arriba).

[Serializable] public class PiezaAmb { public int g; public int forma; public string m; public float[] c; public float[] p; public float[] s; public float r; public bool col; }
[Serializable] public class GrupoAmb { public int id; public string tipo; public string nombre; public float[] p; public float r; public string comb; public bool fisico; public float masa; public bool colision; public int piso; }
[Serializable] public class LuzAmb { public float[] p; public float rango; public float intensidad; public float[] c; }
[Serializable] public class TextoAmb { public string t; public float[] p; public float n; public float tam; public float[] c; }
[Serializable] public class AulaAmb { public string nombre; public int piso; public float[] min; public float[] max; public float[] pizarra; public float[] frente; public float[] puerta; public bool clase; public bool lab; public bool docente; }
[Serializable] public class PuntoAmb { public string tipo; public float[] p; public float r; public int piso; }
[Serializable] public class DetectorAmb { public float[] p; public int piso; }
[Serializable] public class TechoAmb { public int piso; public float z; public float tx; public float ty; public float[] tiles; }
[Serializable] public class OrigenAmb { public float[] p; public int piso; public string nombre; }
[Serializable]
public class DatosAmbientacion
{
    public PiezaAmb[] piezas; public GrupoAmb[] grupos; public LuzAmb[] luces; public TextoAmb[] textos; public AulaAmb[] aulas;
    public PuntoAmb[] puntos; public DetectorAmb[] detectores; public TechoAmb[] techos; public OrigenAmb[] origenes; public float altoTecho;
}

/// <summary>
/// Termina de "amueblar" la FICCT para que parezca una facultad de verdad:
/// cielo raso a 3,55 m (el modelo tenía 12 m hasta la losa), lámparas y luces, proyectores, relojes, estantes,
/// casilleros, bancas, mesas de estudio, cafetería, fotocopias, carteles de aulas, detectores de humo y
/// las paredes del auditorio. Los objetos de madera, papel, cartón y tela son <see cref="Combustible"/>.
/// </summary>
public static class AmbientacionFICCT
{
    public static DatosAmbientacion Datos { get; private set; }
    public static Transform Raiz { get; private set; }

    static readonly Dictionary<string, Material> materiales = new Dictionary<string, Material>();
    static readonly Dictionary<int, List<Light>> lucesPorPiso = new Dictionary<int, List<Light>>();
    static readonly Dictionary<int, Material> lamparasPorPiso = new Dictionary<int, Material>();
    static Mesh cubo, cilindro, esfera;
    static Shader lit;

    public static bool Construir(GameObject edificio)
    {
        if (!CoordenadasFICCT.Listo) return false;
        TextAsset json = Resources.Load<TextAsset>("FICCT/ambientacion");
        if (json == null)
        {
            Debug.LogWarning("AmbientacionFICCT: falta Resources/FICCT/ambientacion.json");
            return false;
        }
        Datos = JsonUtility.FromJson<DatosAmbientacion>(json.text);
        materiales.Clear(); lucesPorPiso.Clear(); lamparasPorPiso.Clear();
        PrepararMallas();

        Raiz = new GameObject("Ambientacion_FICCT").transform;
        int fisicos = ConstruirGrupos();
        int tiles = ConstruirCieloRaso();
        ConstruirLuces();
        ConstruirTextos();
        BajarLuminariasDelModelo(edificio);
        EdificioDestructible.AlExplotar -= AlExplotar;
        EdificioDestructible.AlExplotar += AlExplotar;
        Debug.Log($"FICCT: ambientación lista ({Datos.grupos.Length} objetos, {fisicos} con física/combustibles, {tiles} placas de cielo raso, {Datos.luces.Length} luces).");
        return true;
    }

    static void AlExplotar(Vector3 centro, float radio) => CieloRaso.Derribar(centro, radio * 0.8f);

    // ─────────────────────────────── Utilidades ───────────────────────────────

    public static Vector3 P(float[] p) => CoordenadasFICCT.B(p[0], p[1], p[2]);
    public static Vector3 P(float x, float y, float z) => CoordenadasFICCT.B(x, y, z);
    public static float AlturaTecho(int piso) => Datos != null && Datos.techos != null
        ? CoordenadasFICCT.B(0, 0, PisoZ(piso) + Datos.altoTecho).y
        : CoordenadasFICCT.B(0, 0, PisoZ(piso) + 3.55f).y;

    /// <summary>Tipos de objeto que se pueden romper (las lámparas y placas siguen en la malla fija).</summary>
    static bool Rompible(string tipo)
    {
        switch (tipo)
        {
            case "casilleros": case "mesa": case "banca": case "estante": case "silla": case "basurero": case "caja":
            case "planta": case "dispensador": case "maquina": case "mostrador": case "pantalla": case "proyector":
            case "tablero": case "rack": case "aire": case "reloj": case "letrero":
                return true;
        }
        return false;
    }

    public static float PisoZ(int piso)
    {
        switch (piso)
        {
            case 1: return 1.5f;
            case 2: return CoordenadasFICCT.PisoP2;
            case 3: return CoordenadasFICCT.PisoP3;
            default: return CoordenadasFICCT.PisoP4;
        }
    }

    static void PrepararMallas()
    {
        if (cubo != null) return;
        GameObject t = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cubo = t.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(t);
        t = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cilindro = t.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(t);
        t = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        esfera = t.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(t);
        lit = Shader.Find("Universal Render Pipeline/Lit");
    }

    public static Material Material(string tipo, Color c, int piso = 0)
    {
        string clave = tipo == "emisivo" ? $"emisivo_{piso}" : $"{tipo}_{ColorUtility.ToHtmlStringRGB(c)}";
        if (materiales.TryGetValue(clave, out Material m) && m != null) return m;
        m = new Material(lit != null ? lit : Shader.Find("Standard")) { name = "Amb_" + clave };
        m.SetColor("_BaseColor", c);
        m.color = c;
        float suave = 0.25f, metal = 0f;
        switch (tipo)
        {
            case "metal": suave = 0.55f; metal = 0.6f; break;
            case "plastico": suave = 0.45f; break;
            case "vidrio": suave = 0.9f; break;
            case "madera": suave = 0.3f; break;
            case "papel": case "carton": case "corcho": case "tela": suave = 0.05f; break;
            case "pintura": suave = 0.15f; break;
        }
        m.SetFloat("_Smoothness", suave);
        m.SetFloat("_Metallic", metal);
        if (tipo.StartsWith("emisivo"))
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", c * (tipo == "emisivo" ? 2.2f : 3f));
            if (tipo == "emisivo") lamparasPorPiso[piso] = m;
        }
        materiales[clave] = m;
        return m;
    }

    static Mesh MallaDe(int forma) => forma == 1 || forma == 3 ? cilindro : forma == 2 ? esfera : cubo;

    /// <summary>Matriz local (respecto del pivote del grupo) de una pieza en Unity.</summary>
    static Matrix4x4 MatrizPieza(PiezaAmb pz, Vector3 pivote, Quaternion rotGrupoInv)
    {
        Vector3 pos = P(pz.p);
        Quaternion rot = CoordenadasFICCT.Rotacion(pz.r);
        float e = CoordenadasFICCT.Escala;
        Vector3 escala;
        if (pz.forma == 3)
        {
            // disco (reloj): eje del cilindro apuntando a la "normal" (+x local de Blender)
            rot = Quaternion.LookRotation(CoordenadasFICCT.Direccion(Mathf.Cos(pz.r * Mathf.Deg2Rad), Mathf.Sin(pz.r * Mathf.Deg2Rad), 0f), CoordenadasFICCT.Direccion(0, 0, 1)) * Quaternion.Euler(90f, 0f, 0f);
            escala = new Vector3(pz.s[0], pz.s[2] * 0.5f, pz.s[1]) * e;
        }
        else if (pz.forma == 1)
        {
            escala = new Vector3(pz.s[0], pz.s[2] * 0.5f, pz.s[1]) * e; // el cilindro de Unity mide 2 de alto
        }
        else
        {
            escala = new Vector3(pz.s[0], pz.s[2], pz.s[1]) * e;
        }
        Matrix4x4 mundo = Matrix4x4.TRS(pos, rot, escala);
        return Matrix4x4.TRS(Vector3.zero, rotGrupoInv, Vector3.one) * Matrix4x4.Translate(-pivote) * mundo;
    }

    // ─────────────────────────────── Objetos ───────────────────────────────

    static int ConstruirGrupos()
    {
        Dictionary<int, List<PiezaAmb>> porGrupo = new Dictionary<int, List<PiezaAmb>>();
        foreach (PiezaAmb pz in Datos.piezas)
        {
            if (!porGrupo.TryGetValue(pz.g, out List<PiezaAmb> l)) porGrupo[pz.g] = l = new List<PiezaAmb>();
            l.Add(pz);
        }

        // Lo fijo y no combustible se combina por piso y material (pocas llamadas de dibujo).
        Dictionary<string, List<CombineInstance>> estatico = new Dictionary<string, List<CombineInstance>>();
        Dictionary<string, Material> matEstatico = new Dictionary<string, Material>();
        Transform colisiones = new GameObject("Colisiones").transform;
        colisiones.SetParent(Raiz, false);
        int dinamicos = 0;

        foreach (GrupoAmb g in Datos.grupos)
        {
            if (!porGrupo.TryGetValue(g.id, out List<PiezaAmb> lista)) continue;
            int piso = g.piso > 0 ? g.piso : CoordenadasFICCT.PisoDeZ(g.p[2]);
            Vector3 pivote = P(g.p);
            Quaternion rotGrupo = CoordenadasFICCT.Rotacion(g.r);
            Quaternion inv = Quaternion.Inverse(rotGrupo);
            // Todo lo que se puede romper es un objeto propio (no se fusiona con la malla fija del piso).
            bool rompible = g.colision && Rompible(g.tipo);
            bool propio = g.fisico || !string.IsNullOrEmpty(g.comb) || rompible;
            // Los casilleros son pesados pero se vuelcan (explosiones, empujones).
            if (g.tipo == "casilleros" && !g.fisico) { g.fisico = true; g.masa = 85f; }

            if (!propio)
            {
                foreach (PiezaAmb pz in lista)
                {
                    Material mat = Material(pz.m, new Color(pz.c[0], pz.c[1], pz.c[2]), piso);
                    string clave = $"{piso}|{mat.name}";
                    if (!estatico.TryGetValue(clave, out List<CombineInstance> ci)) { estatico[clave] = ci = new List<CombineInstance>(); matEstatico[clave] = mat; }
                    ci.Add(new CombineInstance { mesh = MallaDe(pz.forma), transform = Matrix4x4.Translate(pivote) * Matrix4x4.Rotate(rotGrupo) * MatrizPieza(pz, pivote, inv) });
                }
                if (g.colision) CrearColisionador(colisiones, g, lista, pivote, rotGrupo, inv, false);
                continue;
            }

            // Objeto propio (se mueve, se puede agarrar o se quema)
            GameObject go = new GameObject($"{g.tipo}_{g.id}");
            go.transform.SetParent(Raiz, false);
            go.transform.SetPositionAndRotation(pivote, rotGrupo);
            Dictionary<Material, List<CombineInstance>> porMat = new Dictionary<Material, List<CombineInstance>>();
            foreach (PiezaAmb pz in lista)
            {
                Material mat = Material(pz.m, new Color(pz.c[0], pz.c[1], pz.c[2]), piso);
                if (!porMat.TryGetValue(mat, out List<CombineInstance> ci)) porMat[mat] = ci = new List<CombineInstance>();
                ci.Add(new CombineInstance { mesh = MallaDe(pz.forma), transform = MatrizPieza(pz, pivote, inv) });
            }
            Mesh malla = Combinar(porMat, out Material[] mats, go.name);
            go.AddComponent<MeshFilter>().sharedMesh = malla;
            MeshRenderer mrPropio = go.AddComponent<MeshRenderer>();
            mrPropio.sharedMaterials = mats;
            // Plantas: modelo real (maceta con hojas) en lugar de las cajas
            if (g.tipo == "planta" && ModelosReales.Existe("Maceta"))
            {
                float altoPlanta = Mathf.Clamp(malla.bounds.size.y, 0.6f, 1.4f);
                GameObject m = ModelosReales.Crear("Maceta", pivote, rotGrupo * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), altoPlanta, go.transform);
                if (m != null)
                {
                    Bounds bm = ModelosReales.Limites(m);
                    m.transform.position += new Vector3(go.transform.TransformPoint(malla.bounds.center).x - bm.center.x, mrPropio.bounds.min.y - bm.min.y, go.transform.TransformPoint(malla.bounds.center).z - bm.center.z);
                    mrPropio.enabled = false;
                }
            }

            if (g.colision)
            {
                BoxCollider box = CrearColisionador(null, g, lista, pivote, rotGrupo, inv, true, go);
                if (g.fisico && box != null)
                {
                    Rigidbody rb = go.AddComponent<Rigidbody>();
                    rb.mass = Mathf.Max(0.5f, g.masa);
                    rb.linearDamping = 0.3f;
                    rb.angularDamping = 0.5f;
                    rb.Sleep();
                    MuebleFisico mueble = go.AddComponent<MuebleFisico>();
                    mueble.Tipo = TipoDe(g.tipo);
                    mueble.Lanzable = g.masa <= 12f;
                    ObjetoLanzable lanz = go.AddComponent<ObjetoLanzable>();
                    lanz.Configurar(g.nombre, g.masa <= 6f ? 2f : 1.5f, true);
                    rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    if (g.tipo == "mesa" || g.tipo == "banca" || g.tipo == "estante")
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

            if (g.colision && go.GetComponent<Collider>() != null && (rompible || g.fisico))
            {
                MuebleDestructible.Agregar(go, g.nombre);
            }

            if (!string.IsNullOrEmpty(g.comb))
            {
                Combustible c = go.AddComponent<Combustible>();
                c.Configurar(Combustible.TipoDe(g.comb), g.nombre, piso);
            }
            dinamicos++;
        }

        // Mallas combinadas fijas
        foreach (KeyValuePair<string, List<CombineInstance>> par in estatico)
        {
            List<CombineInstance> todo = par.Value;
            for (int inicio = 0, parte = 0; inicio < todo.Count; parte++)
            {
                // cortamos en trozos de ~60k vértices para no pasar el límite de 16 bits innecesariamente
                List<CombineInstance> trozo = new List<CombineInstance>();
                int verts = 0;
                while (inicio < todo.Count && verts < 60000)
                {
                    trozo.Add(todo[inicio]);
                    verts += todo[inicio].mesh.vertexCount;
                    inicio++;
                }
                Mesh m = new Mesh { name = $"Amb_{par.Key}_{parte}", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(trozo.ToArray(), true, true);
                GameObject go = new GameObject($"Amb_Fijo_{par.Key}_{parte}");
                go.transform.SetParent(Raiz, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = matEstatico[par.Key];
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
        return dinamicos;
    }

    static TipoMueble TipoDe(string tipo)
    {
        switch (tipo)
        {
            case "silla": return TipoMueble.Silla;
            case "mesa": return TipoMueble.Mesa;
            case "banca": return TipoMueble.Mesa;
            case "estante": return TipoMueble.Estante;
            default: return TipoMueble.Objeto;
        }
    }

    static Mesh Combinar(Dictionary<Material, List<CombineInstance>> porMat, out Material[] mats, string nombre)
    {
        List<CombineInstance> sub = new List<CombineInstance>();
        List<Material> lm = new List<Material>();
        foreach (KeyValuePair<Material, List<CombineInstance>> par in porMat)
        {
            Mesh parcial = new Mesh();
            parcial.CombineMeshes(par.Value.ToArray(), true, true);
            sub.Add(new CombineInstance { mesh = parcial, transform = Matrix4x4.identity });
            lm.Add(par.Key);
        }
        Mesh final = new Mesh { name = nombre };
        final.CombineMeshes(sub.ToArray(), false, false);
        final.RecalculateBounds();
        mats = lm.ToArray();
        return final;
    }

    /// <summary>Un BoxCollider que envuelve las piezas sólidas del grupo (en el marco girado del grupo).</summary>
    static BoxCollider CrearColisionador(Transform padre, GrupoAmb g, List<PiezaAmb> lista, Vector3 pivote, Quaternion rot, Quaternion inv, bool propio, GameObject destino = null)
    {
        Bounds b = new Bounds();
        bool hay = false;
        foreach (PiezaAmb pz in lista)
        {
            if (!pz.col) continue;
            Matrix4x4 m = MatrizPieza(pz, pivote, inv);
            for (int i = 0; i < 8; i++)
            {
                Vector3 esq = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                if (pz.forma == 1 || pz.forma == 3) esq.y *= 2f; // cilindro: alto 2
                Vector3 v = m.MultiplyPoint3x4(esq);
                if (!hay) { b = new Bounds(v, Vector3.zero); hay = true; }
                else b.Encapsulate(v);
            }
        }
        if (!hay) return null;
        GameObject go = destino;
        if (go == null)
        {
            go = new GameObject($"Col_{g.tipo}_{g.id}");
            go.transform.SetParent(padre, false);
            go.transform.SetPositionAndRotation(pivote, rot);
        }
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = Vector3.Max(b.size, Vector3.one * 0.02f);
        return box;
    }

    // ─────────────────────────────── Cielo raso ───────────────────────────────

    static int ConstruirCieloRaso()
    {
        int total = 0;
        Material mat = MaterialCielo();
        foreach (TechoAmb t in Datos.techos)
        {
            // Sectores de ~10 m para poder romper el cielo raso por partes.
            Dictionary<Vector2Int, List<Vector2>> sectores = new Dictionary<Vector2Int, List<Vector2>>();
            for (int i = 0; i + 1 < t.tiles.Length; i += 2)
            {
                Vector2 c = new Vector2(t.tiles[i], t.tiles[i + 1]);
                Vector2Int k = new Vector2Int(Mathf.FloorToInt(c.x / 9.6f), Mathf.FloorToInt(c.y / 9.6f));
                if (!sectores.TryGetValue(k, out List<Vector2> l)) sectores[k] = l = new List<Vector2>();
                l.Add(c);
            }
            foreach (KeyValuePair<Vector2Int, List<Vector2>> par in sectores)
            {
                GameObject go = new GameObject($"CieloRaso_P{t.piso}_{par.Key.x}_{par.Key.y}");
                go.transform.SetParent(Raiz, false);
                CieloRaso cr = go.AddComponent<CieloRaso>();
                cr.Inicializar(t.piso, t.z, t.tx, t.ty, par.Value, mat);
                total += par.Value.Count;
            }
        }
        return total;
    }

    static Material MaterialCielo()
    {
        const int n = 64;
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "Tex_CieloRaso" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                bool borde = x < 2 || y < 2 || x >= n - 1 || y >= n - 1;
                float ruido = Mathf.PerlinNoise(x * 0.35f, y * 0.35f) * 0.05f + (Random.value * 0.025f);
                float v = borde ? 0.62f : 0.93f - ruido;
                tex.SetPixel(x, y, new Color(v, v, v * 0.98f));
            }
        tex.Apply(true);
        Material m = new Material(lit) { name = "Amb_CieloRaso" };
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.05f);
        return m;
    }

    // ─────────────────────────────── Luces y textos ───────────────────────────────

    static void ConstruirLuces()
    {
        Transform padre = new GameObject("Luces").transform;
        padre.SetParent(Raiz, false);
        foreach (LuzAmb l in Datos.luces)
        {
            GameObject go = new GameObject("Luz_Amb");
            go.transform.SetParent(padre, false);
            go.transform.position = P(l.p);
            Light luz = go.AddComponent<Light>();
            luz.type = LightType.Point;
            luz.range = l.rango * CoordenadasFICCT.Escala * HoraDelDia.FactorRangoInteriores;
            luz.intensity = l.intensidad * HoraDelDia.FactorLucesInteriores;
            luz.color = new Color(l.c[0], l.c[1], l.c[2]);
            luz.shadows = LightShadows.None;
            int piso = CoordenadasFICCT.PisoDeZ(l.p[2]);
            if (!lucesPorPiso.TryGetValue(piso, out List<Light> lista)) lucesPorPiso[piso] = lista = new List<Light>();
            lista.Add(luz);
        }
    }

    static void ConstruirTextos()
    {
        Font fuente = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Transform padre = new GameObject("Carteles").transform;
        padre.SetParent(Raiz, false);
        foreach (TextoAmb t in Datos.textos)
        {
            GameObject go = new GameObject("Texto_" + t.t);
            go.transform.SetParent(padre, false);
            float r = t.n * Mathf.Deg2Rad;
            Vector3 normal = CoordenadasFICCT.Direccion(Mathf.Cos(r), Mathf.Sin(r), 0f);
            go.transform.position = P(t.p) + normal * 0.004f;
            go.transform.rotation = Quaternion.LookRotation(-normal, CoordenadasFICCT.Direccion(0, 0, 1));
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = fuente;
            tm.text = t.t;
            tm.fontSize = 64;
            tm.characterSize = t.tam * CoordenadasFICCT.Escala * 0.155f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(t.c[0], t.c[1], t.c[2]);
            go.GetComponent<MeshRenderer>().sharedMaterial = fuente.material;
        }
    }

    /// <summary>Las luminarias del modelo estaban pegadas a la losa (12 m): bajan al cielo raso.</summary>
    static void BajarLuminariasDelModelo(GameObject edificio)
    {
        foreach (Transform t in edificio.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith("Luminaria_Normal_P")) continue;
            if (!int.TryParse(t.name.Substring("Luminaria_Normal_P".Length, 1), out int piso)) continue;
            Vector3 p = t.position;
            float objetivo = AlturaTecho(piso) - 0.03f;
            Renderer r = t.GetComponent<Renderer>();
            float arriba = r != null ? r.bounds.max.y - p.y : 0f;
            t.position = new Vector3(p.x, objetivo - arriba, p.z);
        }
    }

    /// <summary>Corte de energía: piso 0 = todo el edificio.</summary>
    public static void CortarLuz(int piso)
    {
        foreach (Light l in Object.FindObjectsByType<Light>())
        {
            if (l.name != "LuzPuntual_Normal" || !l.enabled) continue;
            if (piso == 0 || CoordenadasFICCT.PisoDeAltura(l.transform.position.y - 0.5f) == piso) l.enabled = false;
        }
        foreach (KeyValuePair<int, List<Light>> par in lucesPorPiso)
        {
            if (piso != 0 && par.Key != piso) continue;
            foreach (Light l in par.Value) if (l != null) l.enabled = false;
        }
        foreach (KeyValuePair<int, Material> par in lamparasPorPiso)
        {
            if (piso != 0 && par.Key != piso) continue;
            if (par.Value != null) par.Value.SetColor("_EmissionColor", Color.black);
        }
    }

    /// <summary>Parpadeo previo a un corte (devuelve la luz si 'encender').</summary>
    public static void EstadoLuz(int piso, bool encender, float factor = 1f)
    {
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (l.name != "LuzPuntual_Normal") continue;
            if (piso == 0 || CoordenadasFICCT.PisoDeAltura(l.transform.position.y - 0.5f) == piso) l.enabled = encender;
        }
        foreach (KeyValuePair<int, List<Light>> par in lucesPorPiso)
        {
            if (piso != 0 && par.Key != piso) continue;
            foreach (Light l in par.Value) if (l != null) { l.enabled = encender; }
        }
        foreach (KeyValuePair<int, Material> par in lamparasPorPiso)
        {
            if (piso != 0 && par.Key != piso) continue;
            if (par.Value != null) par.Value.SetColor("_EmissionColor", encender ? par.Value.GetColor("_BaseColor") * 2.2f * factor : Color.black);
        }
    }

    // ─────────────────────────────── Consultas ───────────────────────────────

    /// <summary>¿El punto (Unity) está dentro del aula? (en planta y en su piso)</summary>
    public static bool DentroDe(AulaAmb a, Vector3 mundo, float margen = 0f)
    {
        Vector3 b = CoordenadasFICCT.ABlender(mundo);
        if (CoordenadasFICCT.PisoDeZ(b.z) != a.piso) return false;
        return b.x >= a.min[0] - margen && b.x <= a.max[0] + margen && b.y >= a.min[1] - margen && b.y <= a.max[1] + margen;
    }

    public static AulaAmb AulaPorNombre(string nombre)
    {
        if (Datos == null) return null;
        foreach (AulaAmb a in Datos.aulas) if (a.nombre == nombre) return a;
        return null;
    }
}

/// <summary>
/// Un sector del cielo raso (placas de 2,4 m). Se rompe por explosiones, por derrumbes y por el calor del fuego:
/// las placas caen con física y el resto se reconstruye.
/// </summary>
public class CieloRaso : MonoBehaviour
{
    static readonly List<CieloRaso> todos = new List<CieloRaso>();

    int piso;
    float zBlender, tx, ty;
    List<Vector2> placas;
    Material material;
    MeshFilter mf;
    readonly List<BoxCollider> colisionadores = new List<BoxCollider>();
    Bounds limites;

    public int Piso => piso;

    public void Inicializar(int piso, float z, float tx, float ty, List<Vector2> placas, Material mat)
    {
        this.piso = piso; zBlender = z; this.tx = tx; this.ty = ty; this.placas = placas; material = mat;
        mf = gameObject.AddComponent<MeshFilter>();
        MeshRenderer mr = gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Reconstruir();
        todos.Add(this);
    }

    void OnDestroy() => todos.Remove(this);

    void Reconstruir()
    {
        List<Vector3> v = new List<Vector3>();
        List<Vector2> uv = new List<Vector2>();
        List<int> tri = new List<int>();
        Vector3 abajo = CoordenadasFICCT.Direccion(0, 0, -1);
        foreach (Vector2 c in placas)
        {
            float x0 = c.x - tx / 2, x1 = c.x + tx / 2, y0 = c.y - ty / 2, y1 = c.y + ty / 2;
            Vector3 a = CoordenadasFICCT.B(x0, y0, zBlender), b = CoordenadasFICCT.B(x1, y0, zBlender),
                    d = CoordenadasFICCT.B(x1, y1, zBlender), e = CoordenadasFICCT.B(x0, y1, zBlender);
            // cara de abajo (mirando hacia el piso) y de arriba
            for (int lado = 0; lado < 2; lado++)
            {
                int i = v.Count;
                Vector3 off = lado == 0 ? Vector3.zero : -abajo * 0.04f;
                v.Add(a + off); v.Add(b + off); v.Add(d + off); v.Add(e + off);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(4, 0)); uv.Add(new Vector2(4, 4)); uv.Add(new Vector2(0, 4));
                Vector3 n = Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]);
                bool haciaAbajo = Vector3.Dot(n, abajo) > 0f;
                bool quiero = lado == 0;
                if (haciaAbajo == quiero) { tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3); }
                else { tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i); tri.Add(i + 3); tri.Add(i + 2); }
            }
        }
        Mesh m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
        mf.sharedMesh = m;
        limites = m.bounds;

        foreach (BoxCollider c in colisionadores) if (c != null) Destroy(c);
        colisionadores.Clear();
        if (placas.Count == 0) return;
        // Un colisionador por placa (el sector puede tener huecos de escalera).
        Vector3 tam = CoordenadasFICCT.Tamano(tx, ty, 0.04f);
        foreach (Vector2 c in placas)
        {
            BoxCollider bc = gameObject.AddComponent<BoxCollider>();
            bc.center = CoordenadasFICCT.B(c.x, c.y, zBlender + 0.02f);
            bc.size = tam;
            colisionadores.Add(bc);
        }
    }

    /// <summary>Hace caer las placas dentro del radio (mundo Unity).</summary>
    public static int Derribar(Vector3 centro, float radio)
    {
        int caidas = 0;
        foreach (CieloRaso cr in todos.ToArray())
        {
            if (cr == null) continue;
            Bounds b = cr.limites; b.Expand(radio * 2f);
            if (!b.Contains(centro)) continue;
            caidas += cr.DerribarLocal(centro, radio);
        }
        return caidas;
    }

    int DerribarLocal(Vector3 centro, float radio)
    {
        List<Vector2> caen = new List<Vector2>();
        foreach (Vector2 c in placas)
        {
            Vector3 p = CoordenadasFICCT.B(c.x, c.y, zBlender);
            if (Mathf.Abs(p.y - centro.y) > radio + 1.5f) continue;
            Vector3 d = p - centro; d.y = 0f;
            if (d.magnitude <= radio) caen.Add(c);
        }
        if (caen.Count == 0) return 0;
        foreach (Vector2 c in caen)
        {
            placas.Remove(c);
            // la placa se parte en dos o tres pedazos que caen
            int partes = Random.Range(2, 4);
            for (int i = 0; i < partes; i++)
            {
                GameObject pedazo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pedazo.name = "Placa_CieloRaso";
                Vector3 off = CoordenadasFICCT.Tamano(tx * Random.Range(-0.3f, 0.3f), ty * Random.Range(-0.3f, 0.3f), 0f);
                pedazo.transform.position = CoordenadasFICCT.B(c.x, c.y, zBlender - 0.05f) + new Vector3(off.x * Mathf.Sign(Random.value - 0.5f), 0f, off.z * Mathf.Sign(Random.value - 0.5f));
                pedazo.transform.rotation = Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f));
                Vector3 t = CoordenadasFICCT.Tamano(tx / partes * 1.4f, ty * 0.6f, 0.04f);
                pedazo.transform.localScale = t;
                pedazo.GetComponent<Renderer>().sharedMaterial = material;
                Rigidbody rb = pedazo.AddComponent<Rigidbody>();
                rb.mass = 6f;
                rb.AddTorque(Random.insideUnitSphere * 3f, ForceMode.VelocityChange);
                ObjetoLanzable o = pedazo.AddComponent<ObjetoLanzable>();
                o.Configurar("placa de cielo raso", 1f, true);
                o.MarcarLanzado(); // al caer, hace daño a quien golpee
                Destroy(pedazo, 90f);
            }
        }
        Reconstruir();
        return caen.Count;
    }
}
