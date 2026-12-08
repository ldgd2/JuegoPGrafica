using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Hace que TODO el edificio de la FICCT sea destructible:
/// 1) Parte los muros, losas y techo del modelo en bloques de ~4 × 3.2 × 4 m (<see cref="FracturadorMallas"/>).
/// 2) Construye una fachada exterior nueva (antepechos, ventanales, muros altos y columnas) en los pisos
///    que el modelo dejaba abiertos, también hecha de bloques destructibles.
/// 3) Lleva un registro por celdas para el derrumbe en cadena: si se cae lo de abajo, lo de arriba se viene abajo.
/// 4) El fuego debilita los bloques cercanos y las explosiones los revientan.
/// 5) Administra los escombros con física (límite de cantidad para no matar el rendimiento).
/// </summary>
public class EdificioDestructible : MonoBehaviour
{
    public static EdificioDestructible Instancia { get; private set; }

    /// <summary>Se dispara (con retardo) cuando cambia la estructura y conviene recalcular el NavMesh.</summary>
    public static event Action AlCambiarEstructura;
    /// <summary>Algo cambió el edificio (escalera caída…): se recalcula el NavMesh.</summary>
    public static void AvisarCambioEstructura() => AlCambiarEstructura?.Invoke();

    [Header("Cuadrícula de fractura (metros de mundo)")]
    [SerializeField] Vector3 tamanoCelda = new Vector3(4f, 3.2f, 4f);

    [Header("Vida de los bloques")]
    [SerializeField] float vidaMuro = 180f;
    [SerializeField] float vidaLosa = 650f;
    [SerializeField] float vidaFachada = 200f;
    [SerializeField] float vidaColumna = 520f;

    [Header("Fuego y escombros")]
    [SerializeField] float danoFuegoPorSegundo = 3.2f;
    [SerializeField] int maximoEscombros = 260;

    static readonly Regex objetivosFractura = new Regex(@"^(P[1-4]_Muros|P[2-4]_Losa|P4_Techo_Superior)");

    readonly Dictionary<Vector3Int, List<BloqueEstructural>> celdas = new Dictionary<Vector3Int, List<BloqueEstructural>>();
    readonly List<(float hora, Vector3Int celda)> revisionesPendientes = new List<(float, Vector3Int)>();
    readonly Dictionary<BloqueEstructural, List<BloqueEstructural>> dependientes = new Dictionary<BloqueEstructural, List<BloqueEstructural>>();
    readonly List<(float hora, BloqueEstructural bloque)> caidasPendientes = new List<(float, BloqueEstructural)>();
    static readonly Queue<GameObject> escombros = new Queue<GameObject>();

    Vector3 origenCuadricula;
    float escalaMundo = 1f;
    bool estructuraCambio;
    float proximoAvisoNavMesh;
    Material matFachada, matColumna, matVidrio;

    public int BloquesTotales { get; private set; }
    public int BloquesRotos { get; private set; }

    // ─────────────────────────────── Construcción ───────────────────────────────

    public void Inicializar(GameObject edificio)
    {
        Instancia = this;
        escombros.Clear();

        origenCuadricula = new Vector3(0f, CoordenadasFICCT.AlturaUnityPiso(CoordenadasFICCT.PisoP1) - 0.05f, 0f);
        escalaMundo = (CoordenadasFICCT.B(1f, 0f, 0f) - CoordenadasFICCT.B(0f, 0f, 0f)).magnitude;
        BuscarMateriales(edificio);

        float t0 = Time.realtimeSinceStartup;
        int fracturados = FracturarModelo(edificio);
        Physics.SyncTransforms();
        int fachada = ConstruirFachada(edificio.transform);
        Physics.SyncTransforms();

        Debug.Log($"EdificioDestructible: {fracturados} bloques del modelo + {fachada} piezas de fachada nueva " +
                  $"({BloquesTotales} destructibles) en {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms.");
        StartCoroutine(DebilitarConFuego());
    }

    void BuscarMateriales(GameObject edificio)
    {
        foreach (Renderer r in edificio.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                if (matFachada == null && m.name.Contains("Fachada")) matFachada = m;
                if (matColumna == null && m.name.Contains("ConcretoEscalera")) matColumna = m;
                if (matVidrio == null && m.name.Contains("Cristal")) matVidrio = m;
            }
        }
        if (matFachada == null)
        {
            foreach (Renderer r in edificio.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial != null && r.sharedMaterial.name.Contains("ParedInterior")) { matFachada = r.sharedMaterial; break; }
            }
        }
        if (matColumna == null) matColumna = matFachada;
    }

    int FracturarModelo(GameObject edificio)
    {
        int creados = 0;
        List<MeshFilter> objetivos = new List<MeshFilter>();
        foreach (MeshFilter mf in edificio.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh != null && objetivosFractura.IsMatch(mf.gameObject.name))
            {
                objetivos.Add(mf);
            }
        }

        foreach (MeshFilter mf in objetivos)
        {
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr == null) continue;

            string n = mf.gameObject.name;
            TipoBloque tipo = n.Contains("Losa") || n.Contains("Techo") ? TipoBloque.Losa : TipoBloque.Muro;
            float vida = tipo == TipoBloque.Losa ? vidaLosa : vidaMuro;

            List<FracturadorMallas.Resultado> partes = FracturadorMallas.Partir(mf, tamanoCelda, origenCuadricula.y);
            if (partes.Count == 0) continue;

            foreach (FracturadorMallas.Resultado parte in partes)
            {
                GameObject go = new GameObject($"{n}_B{parte.celda.x}_{parte.celda.y}_{parte.celda.z}");
                go.layer = mf.gameObject.layer;
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = parte.malla;
                MeshRenderer r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = mr.sharedMaterials;
                MeshCollider mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = parte.malla;

                BloqueEstructural b = go.AddComponent<BloqueEstructural>();
                b.Configurar(tipo, parte.celda, parte.limitesMundo, vida);
                Registrar(b);
                creados++;
            }

            // El original queda solo como contenedor (sin malla visible ni colisión).
            mr.enabled = false;
            foreach (Collider c in mf.GetComponents<Collider>())
            {
                Destroy(c);
            }
        }
        return creados;
    }

    // ─────────────────────────────── Fachada nueva ───────────────────────────────

    struct Lado
    {
        public string nombre;
        public bool ejeX;        // true: la fachada corre a lo largo de X (lados Norte/Sur)
        public float fijo;       // coordenada fija (Y para N/S, X para E/O)
        public Vector2 afuera;   // normal hacia el exterior (Blender XY)
        public float desde, hasta;
    }

    int ConstruirFachada(Transform edificio)
    {
        const float ancho = 28.05f, largo = 49.45f;
        Lado[] lados =
        {
            new Lado { nombre = "Sur", ejeX = true, fijo = -largo, afuera = new Vector2(0, -1), desde = -ancho, hasta = ancho },
            new Lado { nombre = "Norte", ejeX = true, fijo = largo, afuera = new Vector2(0, 1), desde = -ancho, hasta = ancho },
            new Lado { nombre = "Este", ejeX = false, fijo = ancho, afuera = new Vector2(1, 0), desde = -largo, hasta = largo },
            new Lado { nombre = "Oeste", ejeX = false, fijo = -ancho, afuera = new Vector2(-1, 0), desde = -largo, hasta = largo },
        };

        // (piso, z del piso terminado, z de la cara inferior de la losa de arriba)
        (int piso, float z0, float z1)[] pisos =
        {
            (1, CoordenadasFICCT.PisoP1, 10.24f),
            (2, CoordenadasFICCT.PisoP2, 22.5f),
            (3, CoordenadasFICCT.PisoP3, 34.64f),
            (4, CoordenadasFICCT.PisoP4, 47.35f),
        };

        Transform raiz = new GameObject("Fachada_Destructible").transform;
        raiz.SetParent(edificio, true);
        int piezas = 0;

        raizEdificio = edificio;
        foreach (var piso in pisos)
        {
            foreach (Lado lado in lados)
            {
                // Se revisa cada 0,5 m: donde no hay muro del modelo (ni puerta), se levanta fachada con ventanas.
                // Solo quedan abiertas las dos salidas de planta baja (principal al sur, emergencia al este).
                const float paso = 0.5f;
                List<(float a, float b)> abiertos = new List<(float, float)>();
                float inicio = float.NaN;
                for (float t = lado.desde; t < lado.hasta - 0.001f; t += paso)
                {
                    float tc = t + paso * 0.5f;
                    bool abierto = !HayMuroPerimetral(lado, tc, piso.z0, 0.6f) && !HayMuroPerimetral(lado, tc, piso.z0, 2.0f) && !EsSalida(piso.piso, lado, tc);
                    if (abierto && float.IsNaN(inicio)) inicio = t;
                    if (!abierto && !float.IsNaN(inicio)) { abiertos.Add((inicio, t)); inicio = float.NaN; }
                }
                if (!float.IsNaN(inicio)) abiertos.Add((inicio, lado.hasta));

                foreach (var (ta, tb) in abiertos)
                {
                    float longitud = tb - ta;
                    if (longitud < 1.6f)
                    {
                        // Tramo corto: muro macizo hasta la losa
                        piezas += CrearMacizo(raiz, lado, ta, tb, piso.z0, piso.z1);
                        continue;
                    }
                    int vanos = Mathf.Max(1, Mathf.RoundToInt(longitud / 4f));
                    float anchoVano = longitud / vanos;
                    for (int i = 0; i < vanos; i++)
                    {
                        float t0 = ta + i * anchoVano;
                        piezas += CrearVano(raiz, lado, t0, t0 + anchoVano, piso.z0, piso.z1, i == 0, true);
                    }
                }
                Physics.SyncTransforms();
            }
        }

        // Antepecho perimetral en la azotea.
        float techo = 47.7f;
        foreach (Lado lado in lados)
        {
            float longitud = lado.hasta - lado.desde;
            int vanos = Mathf.Max(1, Mathf.RoundToInt(longitud / 4f));
            float anchoVano = longitud / vanos;
            for (int i = 0; i < vanos; i++)
            {
                float t0 = lado.desde + i * anchoVano;
                BloqueEstructural b = Caja(raiz, lado, t0, t0 + anchoVano, techo, techo + 1.1f, 0.3f, 0f, matFachada, TipoBloque.Fachada, vidaFachada, null);
                if (b != null) piezas++;
            }
        }
        return piezas;
    }

    Transform raizEdificio;

    /// <summary>Salidas de planta baja que deben quedar abiertas.</summary>
    static bool EsSalida(int piso, Lado lado, float t)
    {
        if (piso != 1) return false;
        if (lado.nombre == "Sur" && t > 3.8f && t < 11.7f) return true;    // salida principal
        if (lado.nombre == "Este" && t > 12.8f && t < 18.0f) return true;  // salida de emergencia
        return false;
    }

    /// <summary>
    /// ¿Hay un muro (o puerta) del edificio justo en el borde exterior, a esta altura? Ignora muebles, gente,
    /// objetos sueltos y cualquier cosa que esté más de ~1 m hacia adentro.
    /// </summary>
    bool HayMuroPerimetral(Lado lado, float t, float z0, float h)
    {
        Vector3 exterior = PuntoLado(lado, t, 3f, z0 + h);
        Vector3 dir = CoordenadasFICCT.Direccion(-lado.afuera.x, -lado.afuera.y, 0f);
        foreach (RaycastHit hit in Physics.RaycastAll(exterior, dir, 4.1f * escalaMundo, ~0, QueryTriggerInteraction.Ignore))
        {
            Collider c = hit.collider;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
            if (c is CharacterController || c.GetComponentInParent<NPCBase>() != null) continue;
            if (raizEdificio != null && !c.transform.IsChildOf(raizEdificio)) continue;
            string n = c.gameObject.name;
            if (n.StartsWith("building_")) continue;   // fachada vieja: oculta y sin colisión en el juego
            if (n.Contains("Mobiliario") || n.StartsWith("Extintor") || n.StartsWith("Luminaria") || n.StartsWith("Luz_") ||
                n.StartsWith("Panel_") || n.StartsWith("Pulsador") || n.StartsWith("Obstaculo") || n.StartsWith("Campus")) continue;
            if (c.GetComponent<MuebleDestructible>() != null || c.GetComponent<ObjetoLanzable>() != null) continue;
            if (hit.distance < 2.0f * escalaMundo) continue;   // algo afuera del edificio
            return true;
        }
        return false;
    }

    int CrearMacizo(Transform raiz, Lado lado, float t0, float t1, float z0, float z1)
    {
        int n = 0;
        BloqueEstructural apoyo = null;
        float z = z0;
        while (z < z1 - 0.05f)
        {
            float zSig = Mathf.Min(z1, z + 3.2f);
            if (z1 - zSig < 0.8f) zSig = z1;
            if (!HayMuroPerimetral(lado, (t0 + t1) * 0.5f, z, (zSig - z) * 0.5f))
            {
                BloqueEstructural b = Caja(raiz, lado, t0, t1, z, zSig, 0.3f, 0f, matFachada, TipoBloque.Fachada, vidaFachada, apoyo);
                if (b != null) { n++; apoyo = b; }
            }
            z = zSig;
        }
        return n;
    }

    bool VanoYaCerrado(Lado lado, float t, float z0)
    {
        foreach (float h in new[] { 0.6f, 2.0f })
        {
            Vector3 exterior = PuntoLado(lado, t, 3f, z0 + h);
            Vector3 dir = CoordenadasFICCT.Direccion(-lado.afuera.x, -lado.afuera.y, 0f);
            if (Physics.Raycast(exterior, dir, out RaycastHit hit, 4.4f * escalaMundo, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CharacterController>() == null)
                {
                    return true;
                }
            }
        }
        return false;
    }

    int CrearVano(Transform raiz, Lado lado, float t0, float t1, float z0, float z1, bool columnaInicial, bool columnaFinal)
    {
        int n = 0;
        const float antepecho = 1.0f, dintel = 2.7f, grosor = 0.3f;

        // Antepecho (muro bajo), anclado a la losa.
        BloqueEstructural apoyo = Caja(raiz, lado, t0, t1, z0, z0 + antepecho, grosor, 0f, matFachada, TipoBloque.Fachada, vidaFachada, null);
        if (apoyo != null) n++;

        // Ventanal (vidrio rompible)
        n += CrearVidrio(raiz, lado, t0 + 0.05f, t1 - 0.05f, z0 + antepecho, z0 + dintel) ? 1 : 0;

        // Muro alto hasta la losa, en franjas de ~3.2 m para que se rompa por partes.
        float z = z0 + dintel;
        while (z < z1 - 0.05f)
        {
            float zSig = Mathf.Min(z1, z + 3.2f);
            if (z1 - zSig < 0.8f) zSig = z1;
            float tm = (t0 + t1) * 0.5f, hm = (z + zSig) * 0.5f - z0;
            bool yaHay = HayMuroPerimetral(lado, tm, z0, hm) && HayMuroPerimetral(lado, t0 + 0.3f, z0, hm) && HayMuroPerimetral(lado, t1 - 0.3f, z0, hm);
            if (!yaHay)
            {
                BloqueEstructural b = Caja(raiz, lado, t0, t1, z, zSig, grosor, 0f, matFachada, TipoBloque.Fachada, vidaFachada, apoyo);
                if (b != null) { n++; apoyo = b; }
            }
            z = zSig;
        }

        // Columnas en los extremos del vano (sobresalen un poco hacia afuera).
        if (columnaInicial) n += CrearColumna(raiz, lado, t0, z0, z1);
        if (columnaFinal) n += CrearColumna(raiz, lado, t1, z0, z1);
        return n;
    }

    int CrearColumna(Transform raiz, Lado lado, float t, float z0, float z1)
    {
        int n = 0;
        float z = z0;
        BloqueEstructural apoyo = null;
        while (z < z1 - 0.05f)
        {
            float zSig = Mathf.Min(z1 + 0.36f, z + 3.2f);
            if (z1 + 0.36f - zSig < 0.8f) zSig = z1 + 0.36f;
            BloqueEstructural b = Caja(raiz, lado, t - 0.3f, t + 0.3f, z, zSig, 0.6f, 0.15f, matColumna, TipoBloque.Columna, vidaColumna, apoyo);
            if (b != null) { n++; apoyo = b; }
            z = zSig;
        }
        return n;
    }

    Vector3 PuntoLado(Lado lado, float t, float haciaAfuera, float z)
    {
        float x = lado.ejeX ? t : lado.fijo + lado.afuera.x * haciaAfuera;
        float y = lado.ejeX ? lado.fijo + lado.afuera.y * haciaAfuera : t;
        return CoordenadasFICCT.B(x, y, z);
    }

    Quaternion RotacionLado(Lado lado)
    {
        Vector3 alo = lado.ejeX ? CoordenadasFICCT.Direccion(1f, 0f, 0f) : CoordenadasFICCT.Direccion(0f, 1f, 0f);
        Vector3 arriba = CoordenadasFICCT.Direccion(0f, 0f, 1f);
        Vector3 normal = Vector3.Cross(alo, arriba);
        return Quaternion.LookRotation(normal, arriba); // x local = a lo largo, y = arriba, z = grosor
    }

    BloqueEstructural Caja(Transform raiz, Lado lado, float t0, float t1, float z0, float z1, float grosor, float sobresale,
              Material mat, TipoBloque tipo, float vida, BloqueEstructural apoyo)
    {
        if (t1 - t0 < 0.05f || z1 - z0 < 0.05f) return null;

        // La cara exterior queda al ras del borde de la losa (+ lo que sobresale).
        float centroAfuera = sobresale - grosor * 0.5f;
        Vector3 centro = PuntoLado(lado, (t0 + t1) * 0.5f, centroAfuera, (z0 + z1) * 0.5f);

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = $"Fachada_{lado.nombre}_{tipo}";
        go.transform.SetParent(raiz, true);
        go.transform.SetPositionAndRotation(centro, RotacionLado(lado));
        go.transform.localScale = new Vector3(t1 - t0, z1 - z0, grosor) * escalaMundo;
        Renderer r = go.GetComponent<Renderer>();
        if (mat != null) r.sharedMaterial = mat;

        BloqueEstructural b = go.AddComponent<BloqueEstructural>();
        b.Configurar(tipo, FracturadorMallas.Indice(centro, origenCuadricula, tamanoCelda), r.bounds, vida);
        b.Apoyo = apoyo;
        b.Anclado = apoyo == null;
        Registrar(b);
        return b;
    }

    bool CrearVidrio(Transform raiz, Lado lado, float t0, float t1, float z0, float z1)
    {
        Vector3 centro = PuntoLado(lado, (t0 + t1) * 0.5f, -0.12f, (z0 + z1) * 0.5f);
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Fachada_Ventanal";
        go.transform.SetParent(raiz, true);
        go.transform.SetPositionAndRotation(centro, RotacionLado(lado));
        go.transform.localScale = new Vector3(t1 - t0, z1 - z0, 0.04f) * escalaMundo;
        Renderer r = go.GetComponent<Renderer>();
        if (matVidrio != null) r.sharedMaterial = matVidrio;
        go.AddComponent<VidrioFachada>();
        return true;
    }

    // ─────────────────────────────── Registro y derrumbe en cadena ───────────────────────────────

    void Registrar(BloqueEstructural b)
    {
        if (!celdas.TryGetValue(b.Celda, out List<BloqueEstructural> lista))
        {
            lista = new List<BloqueEstructural>();
            celdas[b.Celda] = lista;
        }
        lista.Add(b);
        BloquesTotales++;

        if (b.Apoyo != null)
        {
            if (!dependientes.TryGetValue(b.Apoyo, out List<BloqueEstructural> deps))
            {
                deps = new List<BloqueEstructural>();
                dependientes[b.Apoyo] = deps;
            }
            deps.Add(b);
        }
    }

    public void NotificarBloqueRoto(BloqueEstructural b)
    {
        BloquesRotos++;
        if (celdas.TryGetValue(b.Celda, out List<BloqueEstructural> lista))
        {
            lista.Remove(b);
        }

        // Lo que estaba apoyado explícitamente sobre este bloque (fachada/columnas) se viene abajo.
        if (dependientes.TryGetValue(b, out List<BloqueEstructural> deps))
        {
            foreach (BloqueEstructural d in deps)
            {
                if (d != null) caidasPendientes.Add((Time.time + UnityEngine.Random.Range(0.15f, 0.45f), d));
            }
            dependientes.Remove(b);
        }

        Vector3Int c = b.Celda;
        float ahora = Time.time;
        // Lo que estaba apoyado encima o al lado se revisa con un pequeño retardo (efecto dominó).
        Programar(c + Vector3Int.up, ahora + UnityEngine.Random.Range(0.25f, 0.7f));
        Programar(c, ahora + UnityEngine.Random.Range(0.3f, 0.8f));
        Programar(c + Vector3Int.right, ahora + UnityEngine.Random.Range(0.4f, 1.1f));
        Programar(c + Vector3Int.left, ahora + UnityEngine.Random.Range(0.4f, 1.1f));
        Programar(c + new Vector3Int(0, 0, 1), ahora + UnityEngine.Random.Range(0.4f, 1.1f));
        Programar(c + new Vector3Int(0, 0, -1), ahora + UnityEngine.Random.Range(0.4f, 1.1f));

        estructuraCambio = true;
    }

    void Programar(Vector3Int celda, float hora)
    {
        if (celdas.ContainsKey(celda))
        {
            revisionesPendientes.Add((hora, celda));
        }
    }

    void Update()
    {
        int procesadas = 0;
        for (int i = revisionesPendientes.Count - 1; i >= 0 && procesadas < 6; i--)
        {
            if (revisionesPendientes[i].hora > Time.time) continue;
            Vector3Int celda = revisionesPendientes[i].celda;
            revisionesPendientes.RemoveAt(i);
            procesadas++;
            RevisarApoyo(celda);
        }

        for (int i = caidasPendientes.Count - 1; i >= 0 && procesadas < 10; i--)
        {
            if (caidasPendientes[i].hora > Time.time) continue;
            BloqueEstructural b = caidasPendientes[i].bloque;
            caidasPendientes.RemoveAt(i);
            procesadas++;
            if (b != null && b.EstaVivo) b.Romper(Vector3.down);
        }

        if (estructuraCambio && Time.time >= proximoAvisoNavMesh)
        {
            estructuraCambio = false;
            proximoAvisoNavMesh = Time.time + 3f;
            AlCambiarEstructura?.Invoke();
        }
    }

    bool CeldaTieneEstructura(Vector3Int c, bool soloVertical)
    {
        if (!celdas.TryGetValue(c, out List<BloqueEstructural> lista)) return false;
        foreach (BloqueEstructural b in lista)
        {
            if (b == null || !b.EstaVivo) continue;
            if (!soloVertical || b.Tipo != TipoBloque.Losa) return true;
        }
        return false;
    }

    void RevisarApoyo(Vector3Int c)
    {
        if (!celdas.TryGetValue(c, out List<BloqueEstructural> lista) || lista.Count == 0) return;

        bool hayAbajo = c.y <= 0 || CeldaTieneEstructura(c + Vector3Int.down, false);
        bool hayVerticalAqui = CeldaTieneEstructura(c, true);

        int losasVecinas = 0;
        foreach (Vector3Int d in new[] { Vector3Int.right, Vector3Int.left, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) })
        {
            if (TieneTipo(c + d, TipoBloque.Losa)) losasVecinas++;
        }

        for (int i = lista.Count - 1; i >= 0; i--)
        {
            BloqueEstructural b = lista[i];
            if (b == null || !b.EstaVivo) continue;

            bool cae;
            if (b.Apoyo != null)
            {
                continue; // depende de su pieza de apoyo (se maneja en NotificarBloqueRoto)
            }
            if (b.Anclado)
            {
                cae = !TieneTipo(c, TipoBloque.Losa) && !TieneTipo(c + Vector3Int.down, TipoBloque.Losa);
                if (cae) b.Romper(Vector3.down);
                continue;
            }
            switch (b.Tipo)
            {
                case TipoBloque.Losa:
                    // Una losa se sostiene con muros/columnas debajo o colgada de al menos 2 losas vecinas.
                    cae = !hayVerticalAqui && !CeldaTieneEstructura(c + Vector3Int.down, true) && losasVecinas < 2;
                    break;
                default:
                    // Muros, fachada y columnas necesitan algo debajo (o una losa en su misma celda).
                    cae = !hayAbajo && !TieneTipo(c, TipoBloque.Losa);
                    break;
            }

            if (cae)
            {
                b.Romper(Vector3.down);
            }
        }
    }

    bool TieneTipo(Vector3Int c, TipoBloque tipo)
    {
        if (!celdas.TryGetValue(c, out List<BloqueEstructural> lista)) return false;
        foreach (BloqueEstructural b in lista)
        {
            if (b != null && b.EstaVivo && b.Tipo == tipo) return true;
        }
        return false;
    }

    // ─────────────────────────────── Fuego y explosiones ───────────────────────────────

    IEnumerator DebilitarConFuego()
    {
        WaitForSeconds espera = new WaitForSeconds(1f);
        Collider[] buffer = new Collider[256];
        while (true)
        {
            yield return espera;
            foreach (Fuego f in FindObjectsByType<Fuego>())
            {
                if (f == null || !f.Encendido) continue;
                float radio = 2.5f + 2.2f * Mathf.Max(0.5f, f.transform.lossyScale.x);
                int n = Physics.OverlapSphereNonAlloc(f.transform.position + Vector3.up * 1.5f, radio, buffer, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    BloqueEstructural b = buffer[i] != null ? buffer[i].GetComponent<BloqueEstructural>() : null;
                    if (b == null || !b.EstaVivo) continue;
                    // No quema la losa sobre la que está apoyado el fuego.
                    if (b.Tipo == TipoBloque.Losa && b.Limites.center.y < f.transform.position.y + 0.5f) continue;
                    b.RecibirDano(new InfoDano(danoFuegoPorSegundo * f.PorcentajeIntensidad, TipoDano.Fuego, f.gameObject));
                }
            }
        }
    }

    /// <summary>
    /// Explosión: revienta bloques, ventanas y puertas, empuja objetos y hiere a las personas en el radio.
    /// </summary>
    /// <summary>Se dispara en cada explosión (el cielo raso, el fuego y los muebles reaccionan).</summary>
    public static event System.Action<Vector3, float> AlExplotar;

    public static void Explosion(Vector3 centro, float radio, float dano, GameObject origen = null)
    {
        AlExplotar?.Invoke(centro, radio);
        HashSet<IDanable> golpeados = new HashSet<IDanable>();
        foreach (Collider c in Physics.OverlapSphere(centro, radio, ~0, QueryTriggerInteraction.Ignore))
        {
            Vector3 cercano = PuntoCercano(c, centro);
            float dist = Vector3.Distance(centro, cercano);
            float factor = Mathf.Clamp01(1f - dist / radio);
            if (factor <= 0f) continue;

            Rigidbody rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic)
            {
                rb.AddExplosionForce(dano * 0.35f, centro, radio, 1.2f, ForceMode.Impulse);
            }

            IDanable d = c.GetComponent<IDanable>() ?? c.GetComponentInParent<IDanable>();
            if (d == null || !d.EstaVivo || !golpeados.Add(d)) continue;

            bool persona = d is SaludNPC || d is SaludJugador;
            float cantidad = dano * factor * (persona ? 0.2f : 1f);
            Vector3 dir = (c.bounds.center - centro).normalized;
            d.RecibirDano(new InfoDano(cantidad, TipoDano.Derrumbe, origen, false, cercano, dir));
        }

        EfectosEstructura.Polvo(centro, 4f);
    }

    // ─────────────────────────────── Escombros ───────────────────────────────

    /// <summary>
    /// Crea un trozo de escombro con física. Los grandes hieren a quien caigan encima
    /// y pueden recogerse y lanzarse (los que pesan poco).
    /// </summary>
    /// <summary>Collider.ClosestPoint solo funciona con cajas, esferas, cápsulas y mallas convexas.</summary>
    static Vector3 PuntoCercano(Collider c, Vector3 p)
    {
        if (c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider mc && mc.convex)) return c.ClosestPoint(p);
        return c.bounds.ClosestPoint(p);
    }

    public static GameObject CrearEscombro(Vector3 posicion, float tamano, Color color, Material material, Vector3 velocidad, bool hiere)
    {
        while (escombros.Count >= (Instancia != null ? Instancia.maximoEscombros : 200))
        {
            GameObject viejo = escombros.Dequeue();
            if (viejo != null) Destroy(viejo);
        }

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Escombro";
        go.transform.position = posicion;
        go.transform.rotation = UnityEngine.Random.rotation;
        go.transform.localScale = new Vector3(
            tamano * UnityEngine.Random.Range(0.7f, 1.3f),
            tamano * UnityEngine.Random.Range(0.5f, 1.1f),
            tamano * UnityEngine.Random.Range(0.7f, 1.3f));

        Renderer r = go.GetComponent<Renderer>();
        if (material != null) r.sharedMaterial = material;
        ObjetoLanzable.Pintar(go, color);

        Rigidbody rb = go.AddComponent<Rigidbody>();
        Vector3 s = go.transform.localScale;
        rb.mass = Mathf.Clamp(s.x * s.y * s.z * 900f, 0.5f, 160f);
        rb.linearDamping = 0.05f;
        rb.angularDamping = 0.3f;
        rb.collisionDetectionMode = tamano < 0.35f ? CollisionDetectionMode.Discrete : CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = velocidad;
        rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 4f;

        ObjetoLanzable lanzable = go.AddComponent<ObjetoLanzable>();
        lanzable.Configurar(tamano > 0.6f ? "bloque de concreto" : "trozo de concreto", 1.2f, hiere);
        lanzable.ConfigurarComoEscombro(hiere && tamano > 0.3f);

        escombros.Enqueue(go);
        if (tamano < 0.3f)
        {
            Destroy(go, UnityEngine.Random.Range(10f, 18f));
        }
        return go;
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
    }
}

/// <summary>Ventanal de la fachada nueva: se rompe en esquirlas con cualquier golpe, explosión o calor intenso.</summary>
public class VidrioFachada : MonoBehaviour, IDanable
{
    float vida = 30f;
    bool roto;

    public float VidaActual => vida;
    public float VidaMaxima => 30f;
    public bool EstaVivo => !roto;

    public void RecibirDano(InfoDano info)
    {
        if (roto) return;
        vida -= info.Tipo == TipoDano.Fuego ? info.Cantidad * 0.5f : info.Cantidad;
        if (vida <= 0f) Romper(info.DireccionImpacto);
    }

    public void Prender(float duracion = -1f, float danoQuemaduraPorSegundo = -1f) { }

    public void Romper(Vector3 direccion)
    {
        if (roto) return;
        roto = true;
        Bounds b = GetComponent<Renderer>().bounds;
        Material m = GetComponent<Renderer>().sharedMaterial;
        for (int i = 0; i < 10; i++)
        {
            Vector3 p = new Vector3(UnityEngine.Random.Range(b.min.x, b.max.x), UnityEngine.Random.Range(b.min.y, b.max.y), UnityEngine.Random.Range(b.min.z, b.max.z));
            GameObject e = GameObject.CreatePrimitive(PrimitiveType.Cube);
            e.name = "Esquirla";
            e.transform.position = p;
            e.transform.rotation = UnityEngine.Random.rotation;
            e.transform.localScale = new Vector3(UnityEngine.Random.Range(0.1f, 0.3f), UnityEngine.Random.Range(0.1f, 0.3f), 0.02f);
            if (m != null) e.GetComponent<Renderer>().sharedMaterial = m;
            Rigidbody rb = e.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            rb.linearVelocity = direccion.normalized * UnityEngine.Random.Range(1f, 4f) + UnityEngine.Random.insideUnitSphere * 1.5f;
            Destroy(e, UnityEngine.Random.Range(4f, 7f));
        }
        EfectosEstructura.SonidoGolpe(b.center, 0.35f);
        Destroy(gameObject);
    }
}
