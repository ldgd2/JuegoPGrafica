using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Persona 3D animada (modelos "Ultimate Modular Men/Women" de Quaternius, CC0, en Resources/Personas).
/// Cada FBX trae un esqueleto y todas las piezas de ropa (Cabeza_X, Torso_X, Piernas_X, Pies_X):
/// se deja una pieza de cada tipo, se tiñe con los colores de la identidad y se escala a su estatura.
/// Anima sola según lo rápido que se mueve (quieto / caminar / correr) y expone gestos
/// (golpear, forzar, recibir golpe, morir, quedar tendido).
/// </summary>
public class PersonaAnimada : MonoBehaviour
{
    const float AlturaModelo = 1.81f;       // altura de los modelos originales (m)
    const float VelocidadClipCaminar = 1.35f; // m/s que "recorre" la animación de caminar a escala 1
    const float VelocidadClipCorrer = 4.2f;

    // ─────────────────────────────── Catálogo de ropa ───────────────────────────────

    struct Opcion { public string Nombre; public float Peso; public Opcion(string n, float p) { Nombre = n; Peso = p; } }

    static readonly Opcion[] torsosMujer = { new Opcion("Casual", 4), new Opcion("Punk", 1), new Opcion("Adventurer", 1.5f) };
    static readonly Opcion[] cabezasMujer = { new Opcion("Casual", 3), new Opcion("Adventurer", 2), new Opcion("Punk", 0.6f) };
    static readonly Opcion[] piernasMujer = { new Opcion("Casual", 3), new Opcion("Punk", 1), new Opcion("Adventurer", 1.5f) };

    static readonly Opcion[] torsosHombre = { new Opcion("Casual2", 3), new Opcion("CasualHoodie", 3), new Opcion("Punk", 1), new Opcion("Beach", 1), new Opcion("Adventurer", 1.5f), new Opcion("Farmer", 0.6f) };
    static readonly Opcion[] cabezasHombre = { new Opcion("Casual2", 3), new Opcion("CasualHoodie", 3), new Opcion("Beach", 1.5f), new Opcion("Adventurer", 2), new Opcion("Punk", 0.6f) };
    static readonly Opcion[] piernasHombre = { new Opcion("Casual2", 3), new Opcion("CasualHoodie", 1.5f), new Opcion("Punk", 1), new Opcion("Beach", 0.7f), new Opcion("Adventurer", 1.5f), new Opcion("Farmer", 1.5f) };

    static readonly Color[] coloresPantalon =
    {
        new Color(0.13f, 0.18f, 0.33f), new Color(0.2f, 0.27f, 0.42f), new Color(0.08f, 0.08f, 0.09f), new Color(0.28f, 0.27f, 0.25f),
        new Color(0.38f, 0.33f, 0.24f), new Color(0.22f, 0.25f, 0.18f), new Color(0.45f, 0.45f, 0.47f), new Color(0.32f, 0.16f, 0.12f),
    };
    static readonly Color[] coloresZapatos =
    {
        new Color(0.07f, 0.06f, 0.06f), new Color(0.85f, 0.85f, 0.85f), new Color(0.25f, 0.16f, 0.1f), new Color(0.15f, 0.2f, 0.35f),
        new Color(0.5f, 0.12f, 0.1f), new Color(0.35f, 0.35f, 0.37f),
    };

    static string Sortear(Opcion[] opciones)
    {
        float total = 0f;
        foreach (Opcion o in opciones) total += o.Peso;
        float r = Random.value * total;
        foreach (Opcion o in opciones)
        {
            r -= o.Peso;
            if (r <= 0f) return o.Nombre;
        }
        return opciones[0].Nombre;
    }

    /// <summary>Elige cabeza, torso, piernas, pies y colores para la identidad (docentes y administrativos visten traje).</summary>
    public static void ElegirRopa(IdentidadPersona id, bool traje)
    {
        bool m = id.EsMujer;
        if (traje)
        {
            id.Torso = m ? (Random.value < 0.6f ? "Suit" : "Formal") : "Suit";
            id.Piernas = m ? (id.Torso == "Formal" && Random.value < 0.6f ? "Formal" : "Suit") : "Suit";
            id.Cabeza = m ? (Random.value < 0.5f ? "Suit" : "Formal") : "Suit";
        }
        else
        {
            id.Torso = Sortear(m ? torsosMujer : torsosHombre);
            id.Piernas = Sortear(m ? piernasMujer : piernasHombre);
            id.Cabeza = Sortear(m ? cabezasMujer : cabezasHombre);
        }

        // Piernas y calzado siempre del mismo conjunto: cada pantalón termina donde empieza su calzado
        // (p. ej. el pantalón punk llega a media pierna y lo completan las botas), así no quedan huecos.
        id.Pies = id.Piernas;

        id.ColorPantalon = traje ? new Color(0.1f, 0.1f, 0.12f) : coloresPantalon[Random.Range(0, coloresPantalon.Length)];
        id.ColorZapatos = traje ? new Color(0.06f, 0.05f, 0.05f) : coloresZapatos[Random.Range(0, coloresZapatos.Length)];
    }

    // ─────────────────────────────── Construcción ───────────────────────────────

    struct Datos
    {
        public bool Mujer;
        public float Estatura;
        public string Cabeza, Torso, Piernas, Pies;
        public Color Ropa, Pantalon, Zapatos, Piel, Pelo;
        public bool Mochila;
        public string TexturaCara;
    }

    static readonly Dictionary<bool, GameObject> modelos = new Dictionary<bool, GameObject>();
    static bool avisoFaltaModelo;

    static GameObject Modelo(bool mujer)
    {
        if (!modelos.TryGetValue(mujer, out GameObject m) || m == null)
        {
            m = Resources.Load<GameObject>(mujer ? "Personas/Mujer" : "Personas/Hombre");
            modelos[mujer] = m;
        }
        return m;
    }

    /// <summary>True si los modelos 3D están en el proyecto (si no, se usa la figura de primitivas).</summary>
    public static bool Disponible => Modelo(false) != null && Modelo(true) != null;

    public static PersonaAnimada Construir(Transform padre, IdentidadPersona id)
    {
        if (string.IsNullOrEmpty(id.Torso))
            ElegirRopa(id, id.Rol != null && (id.Rol.StartsWith("Docente") || id.Rol.StartsWith("Administrativo")));
        return Construir(padre, new Datos
        {
            Mujer = id.EsMujer, Estatura = id.Estatura,
            Cabeza = id.Cabeza, Torso = id.Torso, Piernas = id.Piernas, Pies = id.Pies,
            Ropa = id.ColorRopa, Pantalon = id.ColorPantalon, Zapatos = id.ColorZapatos, Piel = id.ColorPiel, Pelo = id.ColorPelo,
            Mochila = id.TieneMochila,
            TexturaCara = id.TexturaCara,
        });
    }

    public static PersonaAnimada Construir(Transform padre, Baja b)
    {
        return Construir(padre, new Datos
        {
            Mujer = b.EsMujer, Estatura = b.Estatura > 0.5f ? b.Estatura : 1.7f,
            Cabeza = b.Cabeza, Torso = b.Torso, Piernas = b.Piernas, Pies = b.Pies,
            Ropa = b.ColorRopa, Pantalon = b.ColorPantalon, Zapatos = b.ColorZapatos, Piel = b.ColorPiel, Pelo = b.ColorPelo,
            Mochila = b.TieneMochila,
        });
    }

    static PersonaAnimada Construir(Transform padre, Datos d)
    {
        GameObject modelo = Modelo(d.Mujer);
        if (modelo == null)
        {
            if (!avisoFaltaModelo)
            {
                avisoFaltaModelo = true;
                Debug.LogWarning("PersonaAnimada: faltan Assets/Resources/Personas/Hombre.fbx y Mujer.fbx; se usan figuras simples.");
            }
            return null;
        }

        GameObject go = Instantiate(modelo, padre, false);
        go.name = "Persona3D";
        go.transform.localPosition = Vector3.zero;
        // Los FBX exportados desde Blender quedan mirando hacia -Z en Unity: se giran para que
        // la cara apunte hacia donde camina el agente (antes "caminaban hacia atrás").
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        go.transform.localScale = Vector3.one;

        PersonaAnimada p = go.AddComponent<PersonaAnimada>();
        p.esMujer = d.Mujer;
        p.Vestir(d);

        // Altura real del modelo importado (por si la escala del FBX no fuese 1 = 1 m).
        float alturaModelo = AlturaModelo;
        float arriba = float.MinValue;
        foreach (Renderer r in p.renderers)
        {
            if (r != null) arriba = Mathf.Max(arriba, r.bounds.max.y);
        }
        float medida = (arriba - go.transform.position.y) / Mathf.Max(0.0001f, go.transform.lossyScale.y);
        if (medida > 0.9f * AlturaModelo && medida < 400f) alturaModelo = medida;

        float escala = Mathf.Clamp(d.Estatura, 1.3f, 2.1f) / alturaModelo;
        go.transform.localScale = Vector3.one * escala;
        p.escala = Mathf.Clamp(d.Estatura, 1.3f, 2.1f) / AlturaModelo;   // tamaño relativo a una persona de 1.81 m
        p.PrepararAnimaciones();
        if (!string.IsNullOrEmpty(d.TexturaCara))
        {
            p.AplicarTexturaCara(d.TexturaCara);
        }
        return p;
    }

    // ─────────────────────────────── Ropa y colores ───────────────────────────────

    readonly List<Renderer> renderers = new List<Renderer>();
    readonly List<Color[]> coloresBase = new List<Color[]>();
    float escala = 1f;
    bool esMujer;

    static string Base(string n)
    {
        int i = n.IndexOf(" (");
        if (i >= 0) n = n.Substring(0, i);
        int p = n.LastIndexOf('.');
        if (p > 0 && p >= n.Length - 4 && int.TryParse(n.Substring(p + 1), out _)) n = n.Substring(0, p);
        return n;
    }

    void Vestir(Datos d)
    {
        // Si una pieza pedida no existe (p. ej. nombre de otro género) se usa la primera disponible.
        Dictionary<string, List<SkinnedMeshRenderer>> porTipo = new Dictionary<string, List<SkinnedMeshRenderer>>();
        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            string n = smr.gameObject.name;
            int g = n.IndexOf('_');
            if (g <= 0) continue;
            string tipo = n.Substring(0, g);
            if (!porTipo.TryGetValue(tipo, out List<SkinnedMeshRenderer> l)) porTipo[tipo] = l = new List<SkinnedMeshRenderer>();
            l.Add(smr);
        }

        Elegir(porTipo, "Cabeza", d.Cabeza, d);
        Elegir(porTipo, "Torso", d.Torso, d);
        Elegir(porTipo, "Piernas", d.Piernas, d);
        Elegir(porTipo, "Pies", d.Piernas, d);
        if (porTipo.TryGetValue("Mochila", out List<SkinnedMeshRenderer> mochilas))
        {
            foreach (SkinnedMeshRenderer m in mochilas)
            {
                if (d.Mochila && m == mochilas[0]) { m.updateWhenOffscreen = false; renderers.Add(m); coloresBase.Add(ColoresOriginales(m)); }
                else Destroy(m.gameObject);
            }
        }
    }

    void Elegir(Dictionary<string, List<SkinnedMeshRenderer>> porTipo, string tipo, string conjunto, Datos d)
    {
        if (!porTipo.TryGetValue(tipo, out List<SkinnedMeshRenderer> lista) || lista.Count == 0) return;
        SkinnedMeshRenderer elegido = lista.Find(r => r.gameObject.name == $"{tipo}_{conjunto}") ?? lista[Random.Range(0, lista.Count)];
        foreach (SkinnedMeshRenderer r in lista)
        {
            if (r != elegido) Destroy(r.gameObject);
        }
        elegido.updateWhenOffscreen = false;
        elegido.gameObject.SetActive(true);
        Tenir(elegido, tipo, d);
    }

    void Tenir(SkinnedMeshRenderer r, string tipo, Datos d)
    {
        Material[] mats = r.sharedMaterials;
        Mesh malla = r.sharedMesh;

        // Material principal de la pieza (el que más triángulos cubre, sin contar piel ni pelo).
        int principal = -1;
        int maxIndices = -1;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null) continue;
            string n = Base(mats[i].name);
            if (EsPiel(n) || EsPelo(n) || Conservar(n)) continue;
            int cuenta = malla != null && i < malla.subMeshCount ? (int)malla.GetSubMesh(i).indexCount : 0;
            if (cuenta > maxIndices) { maxIndices = cuenta; principal = i; }
        }

        Color[] finales = new Color[mats.Length];
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null) continue;
            string n = Base(mats[i].name);
            Color original = ColorDe(mats[i]);
            Color c = original;

            if (EsPiel(n))
            {
                c = n.Contains("Darker") ? d.Piel * 0.85f : d.Piel;
            }
            else if (tipo == "Cabeza")
            {
                if (n.StartsWith("Eyebrow")) c = d.Pelo * 0.75f;
                else if (!Conservar(n) && !n.StartsWith("Eye")) c = d.Pelo;
            }
            else if (EsPelo(n))
            {
                c = d.Pelo;
            }
            else if (i == principal)
            {
                c = tipo == "Torso" ? d.Ropa : tipo == "Piernas" ? d.Pantalon : tipo == "Pies" ? d.Zapatos : original;
                if (tipo == "Torso" && n == "Suit") c = Color.Lerp(d.Ropa, new Color(0.08f, 0.08f, 0.1f), 0.55f);
            }
            c.a = 1f;
            finales[i] = c;
        }

        renderers.Add(r);
        coloresBase.Add(finales);
        AplicarColores(r, finales, 0f);
    }

    static Color[] ColoresOriginales(Renderer r)
    {
        Material[] mats = r.sharedMaterials;
        Color[] c = new Color[mats.Length];
        for (int i = 0; i < mats.Length; i++) c[i] = mats[i] != null ? ColorDe(mats[i]) : Color.gray;
        return c;
    }

    static bool EsPiel(string n) => n.StartsWith("Skin");
    static bool EsPelo(string n) => n.StartsWith("Hair") || n.StartsWith("Eyebrow") || n.StartsWith("Moustache");
    static bool Conservar(string n) => n == "Eye" || n == "Earrings" || n == "Gold" || n.StartsWith("Worker") || n == "Pink" || n == "Tie";

    static Color ColorDe(Material m)
    {
        if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
        if (m.HasProperty("_Color")) return m.GetColor("_Color");
        return Color.gray;
    }

    static readonly int idBaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int idColor = Shader.PropertyToID("_Color");

    static void AplicarColores(Renderer r, Color[] colores, float apagado)
    {
        Color muerto = new Color(0.2f, 0.19f, 0.19f);
        for (int i = 0; i < colores.Length; i++)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            Color c = Color.Lerp(colores[i], muerto, apagado);
            mpb.SetColor(idBaseColor, c);
            mpb.SetColor(idColor, c);
            r.SetPropertyBlock(mpb, i);
        }
    }

    /// <summary>Coloca la foto recortada del rostro sobre una malla 3D curva ajustada a la cara del personaje.</summary>
    public void AplicarTexturaCara(string rutaResources)
    {
        if (string.IsNullOrEmpty(rutaResources)) return;
        Texture2D tex = Resources.Load<Texture2D>(rutaResources);
        if (tex == null)
        {
            Debug.LogWarning($"PersonaAnimada: no se encontró textura de cara '{rutaResources}'.");
            return;
        }

        SkinnedMeshRenderer cabezaSmr = null;
        foreach (Renderer r in renderers)
        {
            if (r != null && r.gameObject.name.StartsWith("Cabeza") && r is SkinnedMeshRenderer smr)
            {
                cabezaSmr = smr;
                break;
            }
        }

        Transform huesoCabeza = null;
        if (cabezaSmr != null && cabezaSmr.bones != null)
        {
            foreach (Transform b in cabezaSmr.bones)
            {
                if (b != null && b.name.ToLower().Contains("head"))
                {
                    huesoCabeza = b;
                    break;
                }
            }
        }
        if (huesoCabeza == null)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLower().Contains("head"))
                {
                    huesoCabeza = t;
                    break;
                }
            }
        }
        if (huesoCabeza == null) huesoCabeza = transform;

        Vector3 frenteMundo = (transform.parent != null ? transform.parent.forward : -transform.forward).normalized;
        Vector3 arribaMundo = Vector3.up;
        float estaturaReal = Mathf.Clamp(escala, 0.7f, 1.3f);

        Vector3 centroCabezaMundo = huesoCabeza != transform
            ? huesoCabeza.position + arribaMundo * (0.062f * estaturaReal)
            : transform.position + arribaMundo * (1.64f * estaturaReal);

        float anchoCara = 0.132f * estaturaReal;
        float aspecto = tex.height > 0 ? (float)tex.width / tex.height : 0.85f;
        float altoCara = anchoCara / Mathf.Clamp(aspecto, 0.65f, 1.30f);

        GameObject placa = new GameObject("Cara_Decano_Foto");
        placa.transform.position = centroCabezaMundo + frenteMundo * (0.104f * estaturaReal);
        placa.transform.rotation = Quaternion.LookRotation(-frenteMundo, arribaMundo);
        placa.transform.localScale = Vector3.one;
        placa.transform.SetParent(huesoCabeza, true);

        MeshFilter mf = placa.AddComponent<MeshFilter>();
        mf.sharedMesh = ConstruirMallaCurvaCara(anchoCara, altoCara, estaturaReal);

        Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                 ?? Shader.Find("Universal Render Pipeline/Unlit")
                 ?? Shader.Find("Sprites/Default");
        Material mat = new Material(sh);
        mat.mainTexture = tex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
        if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.35f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.renderQueue = 2450;

        MeshRenderer rendPlaca = placa.AddComponent<MeshRenderer>();
        rendPlaca.sharedMaterial = mat;
        rendPlaca.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static Mesh ConstruirMallaCurvaCara(float ancho, float alto, float estaturaReal)
    {
        // En el espacio local de LookRotation(-frente, arriba):
        // -Z apunta hacia adelante (hacia la cámara que mira al personaje), +X a la izquierda del espectador, +Y arriba.
        const int cols = 18;
        const int filas = 22;
        int totalVerts = (cols + 1) * (filas + 1);
        Vector3[] verts = new Vector3[totalVerts];
        Vector2[] uvs = new Vector2[totalVerts];

        float halfW = ancho * 0.5f;
        float halfH = alto * 0.5f;

        for (int r = 0; r <= filas; r++)
        {
            float v = (float)r / filas;
            float y = Mathf.Lerp(-halfH, halfH, v);
            float dy = (v - 0.5f) * 2f; // -1..1

            for (int c = 0; c <= cols; c++)
            {
                float u = (float)c / cols;
                // En LookRotation(-frente): -X es derecha del espectador (u=1) y +X izquierda del espectador (u=0).
                float x = Mathf.Lerp(halfW, -halfW, u);
                float dx = (u - 0.5f) * 2f; // -1..1

                // Curva envolvente hacia atrás en mejillas y frente/mentón + ligero relieve para la nariz.
                float curvaBordes = (dx * dx * 0.022f + dy * dy * 0.008f) * estaturaReal;
                float distNariz = Mathf.Sqrt(dx * dx * 4.5f + (v - 0.50f) * (v - 0.50f) * 18f);
                float relieveNariz = Mathf.Max(0f, 1f - distNariz) * 0.012f * estaturaReal;

                // En local -Z es hacia adelante del rostro.
                float z = (-relieveNariz + curvaBordes);

                int idx = r * (cols + 1) + c;
                verts[idx] = new Vector3(x, y, z);
                uvs[idx] = new Vector2(u, v);
            }
        }

        List<int> tris = new List<int>(cols * filas * 6);
        for (int r = 0; r < filas; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int i00 = r * (cols + 1) + c;
                int i10 = i00 + 1;
                int i01 = i00 + (cols + 1);
                int i11 = i01 + 1;

                tris.Add(i00); tris.Add(i01); tris.Add(i11);
                tris.Add(i00); tris.Add(i11); tris.Add(i10);
            }
        }

        Mesh m = new Mesh();
        m.name = "Malla_Cara_Decano";
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris.ToArray();
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>Saca la mochila del modelo (alguien se la llevó).</summary>
    public void QuitarMochila()
    {
        for (int i = renderers.Count - 1; i >= 0; i--)
        {
            if (renderers[i] != null && renderers[i].gameObject.name.StartsWith("Mochila"))
            {
                Destroy(renderers[i].gameObject);
                renderers.RemoveAt(i);
                coloresBase.RemoveAt(i);
            }
        }
    }

    /// <summary>Apaga los colores (cuerpo sin vida). 0 = normal, 1 = gris.</summary>
    public void Apagar(float cantidad)
    {
        for (int i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] != null) AplicarColores(renderers[i], coloresBase[i], cantidad);
        }
    }

    // ─────────────────────────────── Animación ───────────────────────────────

    // Legacy (si el FBX se importó como "Legacy", ver Editor/ImportadorPersonas.cs) o Playables (Generic).
    Animation anim;
    readonly Dictionary<string, string> nombresLegacy = new Dictionary<string, string>();

    Animator animator;
    PlayableGraph grafo;
    AnimationMixerPlayable mezcla;
    readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
    AnimationClipPlayable actualP, previoP;
    string actualClip;
    bool actualBucle;
    float fade, fadeDuracion;

    Vector3 posAnterior;
    float velocidadSuave;
    float gestoHasta;
    bool muerto, tendido;
    int sentado;            // 0 = no, 1 = sentado atento, 2 = sentado escribiendo

    static readonly string[] nombresClips = { "Idle", "Idle_Neutral", "Walk", "Run", "Death", "HitRecieve", "HitRecieve_2", "Interact", "Wave", "Punch_Right", "Punch_Left", "Roll", "Kick_Right", "Sit", "Sit_Write",
        "Toser", "Muerte_Asfixia", "Muerte_Aplastado", "Muerte_Quemado", "Muerte_Caida", "Muerte_Herida",
        "Correr_Ardiendo", "Cayendo", "Cayendo_Bolita", "Cayendo_Cubrirse", "Muerte_Golpe", "Muerte_Electrocutado", "Muerte_Infarto", "Muerte_Pisoteado", "Muerte_Extintor" };

    static string NombreCorto(string completo)
    {
        int i = completo.LastIndexOf('|');
        return i >= 0 ? completo.Substring(i + 1) : completo;
    }

    void PrepararAnimaciones()
    {
        posAnterior = transform.position;

        anim = GetComponent<Animation>();
        if (anim != null && anim.GetClipCount() > 0)
        {
            foreach (AnimationState s in anim)
            {
                nombresLegacy[NombreCorto(s.name)] = s.name;
            }
            anim.cullingType = AnimationCullingType.BasedOnRenderers;
            anim.playAutomatically = false;
            foreach (string n in new[] { "Idle", "Idle_Neutral", "Walk", "Run", "Sit", "Sit_Write" })
            {
                if (nombresLegacy.TryGetValue(n, out string real)) anim[real].wrapMode = WrapMode.Loop;
            }
            Reproducir(Random.value < 0.5f ? "Idle" : "Idle_Neutral", 0f, true);
            if (nombresLegacy.TryGetValue("Idle", out string idle)) anim[idle].normalizedTime = Random.value;
            return;
        }

        // Importado como Generic: se reproducen los clips con un PlayableGraph sobre el Animator.
        anim = null;
        animator = GetComponent<Animator>();
        if (animator == null) animator = gameObject.AddComponent<Animator>();
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        animator.applyRootMotion = false;
        foreach (AnimationClip c in Resources.LoadAll<AnimationClip>(esMujer ? "Personas/Mujer" : "Personas/Hombre"))
        {
            if (c.legacy) continue;
            clips[NombreCorto(c.name)] = c;
        }
        if (clips.Count == 0)
        {
            Debug.LogWarning("PersonaAnimada: el modelo no tiene animaciones utilizables. Usa el menú FICCT > Reimportar modelos de personas.");
            return;
        }
        grafo = PlayableGraph.Create("Persona3D");
        grafo.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mezcla = AnimationMixerPlayable.Create(grafo, 2);
        AnimationPlayableOutput salida = AnimationPlayableOutput.Create(grafo, "Anim", animator);
        salida.SetSourcePlayable(mezcla);
        grafo.Play();
        Reproducir("Idle", 0f, true);
    }

    void OnDestroy()
    {
        if (grafo.IsValid()) grafo.Destroy();
    }

    public bool Tiene(string clip) => anim != null ? nombresLegacy.ContainsKey(clip) : clips.ContainsKey(clip);

    float Duracion(string clip)
    {
        if (anim != null) return nombresLegacy.TryGetValue(clip, out string real) ? anim[real].length : 0f;
        return clips.TryGetValue(clip, out AnimationClip c) ? c.length : 0f;
    }

    void Reproducir(string clip, float transicion, bool bucle, float velocidad = 1f, bool desdeElFinal = false)
    {
        if (!Tiene(clip)) return;

        if (anim != null)
        {
            string real = nombresLegacy[clip];
            AnimationState st = anim[real];
            st.wrapMode = bucle ? WrapMode.Loop : WrapMode.ClampForever;
            st.speed = velocidad;
            if (actualClip != clip || !bucle)
            {
                if (transicion > 0f) anim.CrossFade(real, transicion, PlayMode.StopAll);
                else anim.Play(real, PlayMode.StopAll);
                if (!bucle) st.time = desdeElFinal ? st.length : 0f;
            }
            actualClip = clip;
            actualBucle = bucle;
            return;
        }

        if (!grafo.IsValid()) return;
        if (actualClip == clip && bucle && actualP.IsValid())
        {
            actualP.SetSpeed(velocidad);
            return;
        }
        if (previoP.IsValid())
        {
            grafo.Disconnect(mezcla, 1);
            previoP.Destroy();
        }
        if (actualP.IsValid())
        {
            grafo.Disconnect(mezcla, 0);
            previoP = actualP;
            grafo.Connect(previoP, 0, mezcla, 1);
        }
        actualP = AnimationClipPlayable.Create(grafo, clips[clip]);
        actualP.SetSpeed(velocidad);
        if (desdeElFinal) actualP.SetTime(clips[clip].length);
        grafo.Connect(actualP, 0, mezcla, 0);
        actualClip = clip;
        actualBucle = bucle;
        fadeDuracion = Mathf.Max(0.0001f, transicion);
        fade = transicion > 0f && previoP.IsValid() ? 0f : 1f;
        mezcla.SetInputWeight(0, fade);
        mezcla.SetInputWeight(1, 1f - fade);
    }

    void AjustarVelocidad(float v)
    {
        if (anim != null)
        {
            if (actualClip != null && nombresLegacy.TryGetValue(actualClip, out string real)) anim[real].speed = v;
        }
        else if (actualP.IsValid())
        {
            actualP.SetSpeed(v);
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Playables: mezcla y bucle manual (los clips Generic no se marcaron como "Loop Time").
        if (anim == null && grafo.IsValid())
        {
            if (fade < 1f)
            {
                fade = Mathf.Min(1f, fade + dt / fadeDuracion);
                mezcla.SetInputWeight(0, fade);
                mezcla.SetInputWeight(1, 1f - fade);
            }
            if (actualP.IsValid())
            {
                double largo = clips[actualClip].length;
                double t = actualP.GetTime();
                if (actualBucle && largo > 0.01 && t > largo) actualP.SetTime(t % largo);
                else if (!actualBucle && t > largo) actualP.SetTime(largo);
            }
        }

        Vector3 p = transform.position;
        Vector3 delta = p - posAnterior;
        posAnterior = p;
        delta.y = 0f;
        float v = Mathf.Min(delta.magnitude / dt, 9f);
        velocidadSuave = Mathf.Lerp(velocidadSuave, v, 1f - Mathf.Exp(-dt * 8f));

        if (muerto || tendido || Time.time < gestoHasta) return;

        if (sentado > 0)
        {
            Reproducir(sentado == 2 && Tiene("Sit_Write") ? "Sit_Write" : "Sit", 0.45f, true);
            return;
        }

        float vm = velocidadSuave / Mathf.Max(0.3f, escala); // velocidad equivalente a escala 1
        if (vm < 0.25f)
        {
            Reproducir(actualClip == "Idle_Neutral" ? "Idle_Neutral" : "Idle", 0.25f, true);
        }
        else if (vm < 2.9f)
        {
            Reproducir("Walk", 0.2f, true);
            AjustarVelocidad(Mathf.Clamp(vm / VelocidadClipCaminar, 0.55f, 1.8f));
        }
        else
        {
            Reproducir("Run", 0.2f, true);
            AjustarVelocidad(Mathf.Clamp(vm / VelocidadClipCorrer, 0.7f, 1.5f));
        }
    }

    // ─────────────────────────────── Gestos públicos ───────────────────────────────

    /// <summary>Animación de una sola vez (golpe, forcejeo, saludo…). No interrumpe un gesto en curso salvo 'forzar'.</summary>
    public void Gesto(string clip, float velocidad = 1f, bool forzar = false)
    {
        if (muerto || tendido || !Tiene(clip)) return;
        if (!forzar && Time.time < gestoHasta) return;
        Reproducir(clip, 0.12f, false, velocidad);
        gestoHasta = Time.time + Duracion(clip) / Mathf.Max(0.1f, velocidad) * 0.92f;
    }

    public void Golpear() => Gesto(Random.value < 0.5f ? "Punch_Right" : "Punch_Left", 1.1f);
    public void Forcejear() => Gesto("Interact", 0.9f);
    public void RecibirGolpe() => Gesto(Random.value < 0.5f ? "HitRecieve" : "HitRecieve_2", 1f, true);
    public void Saludar() => Gesto("Wave");

    /// <summary>Gesto de explicar algo (docente frente a la pizarra).</summary>
    public void Explicar() => Gesto(Random.value < 0.6f ? "Interact" : "Wave", Random.Range(0.6f, 0.85f));

    /// <summary>¿Tiene la animación de estar sentado? (modelos viejos no la traen)</summary>
    public bool PuedeSentarse => Tiene("Sit");

    /// <summary>Sentado en un pupitre (true) o de pie (false). 'escribiendo' baja la cabeza al cuaderno.</summary>
    public void Sentar(bool valor, bool escribiendo = false)
    {
        int nuevo = valor ? (escribiendo ? 2 : 1) : 0;
        if (sentado == nuevo) return;
        sentado = nuevo;
        gestoHasta = 0f;
        if (nuevo == 0) { actualClip = null; Reproducir("Idle", 0.35f, true); }
    }

    public bool Sentado => sentado > 0;

    /// <summary>Cae muerto (la animación queda congelada en el último cuadro).</summary>
    public void Morir() => Morir(TipoDano.Generico, false);

    /// <summary>
    /// Muere con la animación de su causa: asfixia (tose, cae de rodillas y se desploma), aplastado (se cubre
    /// y el golpe lo derriba), quemado (agita los brazos y se retuerce), caída (de bruces) o herida (se sienta y cae de espaldas).
    /// </summary>
    public void Morir(TipoDano causa, bool sinCausaUsarClasica = false)
    {
        if (muerto) return;
        muerto = true;
        tendido = false;
        sentado = 0;
        string clip = ClipMuerte(causa);
        if (sinCausaUsarClasica && causa == TipoDano.Generico) clip = "Death";
        if (!Tiene(clip)) clip = "Death";
        Reproducir(clip, 0.15f, false);
    }

    /// <summary>Muere con la animación de su causa y, si alguien lo mató, del arma ("tubo", "extintor"…).</summary>
    public void Morir(TipoDano causa, string arma)
    {
        if (muerto) return;
        muerto = true;
        tendido = false;
        sentado = 0;
        string clip = ClipMuerte(causa, arma);
        if (!Tiene(clip)) clip = ClipMuerte(causa);
        if (!Tiene(clip)) clip = "Death";
        Reproducir(clip, 0.15f, false);
    }

    public static string ClipMuerte(TipoDano causa, string arma = null)
    {
        if (arma == "extintor") return "Muerte_Extintor";
        if (arma == "tubo" || arma == "golpe") return "Muerte_Golpe";
        switch (causa)
        {
            case TipoDano.Humo:
            case TipoDano.Asfixia: return "Muerte_Asfixia";
            case TipoDano.Fuego: return "Muerte_Quemado";
            case TipoDano.Derrumbe: return "Muerte_Aplastado";
            case TipoDano.Contundente: return "Muerte_Golpe";
            case TipoDano.Caida: return "Muerte_Caida";
            case TipoDano.Electrico: return "Muerte_Electrocutado";
            case TipoDano.Pisoteo: return "Muerte_Pisoteado";
            case TipoDano.Infarto: return "Muerte_Infarto";
            default: return "Muerte_Herida";
        }
    }

    public float DuracionMuerte(TipoDano causa, string arma)
    {
        string c = ClipMuerte(causa, arma);
        if (Tiene(c)) return Duracion(c);
        return DuracionMuerte(causa);
    }

    /// <summary>Reproduce un clip en bucle (correr ardiendo, cayendo, correr…).</summary>
    public void Bucle(string clip, float velocidad = 1f)
    {
        if (Tiene(clip)) Reproducir(clip, 0.15f, true, velocidad);
    }

    /// <summary>Duración de la animación de muerte de esa causa (para la cámara de muertes).</summary>
    public float DuracionMuerte(TipoDano causa)
    {
        string c = ClipMuerte(causa);
        return Tiene(c) ? Duracion(c) : Duracion("Death");
    }

    /// <summary>Tose doblado (en el humo).</summary>
    public void Toser() => Gesto("Toser", Random.Range(0.85f, 1.1f));

    public bool Muerto => muerto;

    /// <summary>Herido en el suelo (true) o de pie (false).</summary>
    public bool Tendido
    {
        get => tendido;
        set
        {
            if (muerto || tendido == value) return;
            tendido = value;
            sentado = 0;
            if (value) Reproducir("Death", 0.3f, false, 1f, desdeElFinal: true);
            else { actualClip = null; gestoHasta = 0f; Reproducir("Idle", 0.4f, true); }
        }
    }

    /// <summary>Busca la persona 3D dentro de un NPC o cuerpo.</summary>
    public static PersonaAnimada De(Component c)
    {
        if (c == null) return null;
        PersonaAnimada p = c.GetComponentInChildren<PersonaAnimada>();
        return p != null ? p : null;
    }
}
