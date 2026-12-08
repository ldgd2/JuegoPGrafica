using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

public enum TipoCombustible { Madera, Papel, Carton, Tela, Plastico }

/// <summary>
/// Algo que puede arder: se calienta con el fuego cercano, se enciende al pasar su punto de ignición,
/// quema su carga (más grande = dura más y calienta más), se oscurece y al final queda carbonizado.
/// Si lo apagas con el extintor se enfría, pero puede volver a prender si el fuego de al lado sigue.
/// </summary>
public class Combustible : MonoBehaviour
{
    public static readonly List<Combustible> Todos = new List<Combustible>();

    public TipoCombustible Tipo = TipoCombustible.Madera;
    public string Nombre = "objeto";
    public int Piso;
    public float Temperatura = 20f;
    public bool Ardiendo { get; private set; }
    public bool Carbonizado { get; private set; }
    public float Intensidad { get; private set; }
    public float Carga { get; private set; }
    public Fuego FuegoActual => fuego;

    float cargaInicial = 60f;
    float tiempoArdiendo;
    float tiempoIntenso;
    int techosDerribados;
    Fuego fuego;
    Renderer[] renderers;
    MaterialPropertyBlock mpb;
    float ultimoTinte = 1f;

    public static TipoCombustible TipoDe(string s)
    {
        switch (s)
        {
            case "papel": case "corcho": return TipoCombustible.Papel;
            case "carton": return TipoCombustible.Carton;
            case "tela": return TipoCombustible.Tela;
            case "plastico": return TipoCombustible.Plastico;
            default: return TipoCombustible.Madera;
        }
    }

    public float Ignicion
    {
        get
        {
            switch (Tipo)
            {
                case TipoCombustible.Papel: return 200f;
                case TipoCombustible.Carton: return 230f;
                case TipoCombustible.Tela: return 250f;
                case TipoCombustible.Plastico: return 330f;
                default: return 290f;
            }
        }
    }

    /// <summary>Calor que emite al arder a máxima intensidad (°/s a 1 m).</summary>
    public float Potencia
    {
        get
        {
            float baseTipo = Tipo == TipoCombustible.Papel ? 45f : Tipo == TipoCombustible.Carton ? 55f : Tipo == TipoCombustible.Plastico ? 70f : 60f;
            return baseTipo * Mathf.Clamp(0.6f + Radio, 0.7f, 2.2f);
        }
    }

    public Bounds Limites
    {
        get
        {
            if (renderers == null || renderers.Length == 0) return new Bounds(transform.position, Vector3.one * 0.5f);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) if (renderers[i] != null) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }

    public float Radio
    {
        get
        {
            Bounds b = Limites;
            return Mathf.Max(b.extents.x, b.extents.z);
        }
    }

    public void Configurar(TipoCombustible tipo, string nombre, int piso)
    {
        Tipo = tipo;
        Nombre = nombre;
        Piso = piso;
        renderers = GetComponentsInChildren<Renderer>();
        Bounds b = Limites;
        float volumen = Mathf.Max(0.01f, b.size.x * b.size.y * b.size.z);
        float porTipo = tipo == TipoCombustible.Papel ? 25f : tipo == TipoCombustible.Carton ? 35f : tipo == TipoCombustible.Tela ? 45f : tipo == TipoCombustible.Plastico ? 50f : 70f;
        cargaInicial = Mathf.Clamp(porTipo * (0.6f + volumen * 1.5f), 20f, 240f);
        Carga = cargaInicial;
    }

    void Awake()
    {
        if (renderers == null) renderers = GetComponentsInChildren<Renderer>();
        if (Carga <= 0f) Carga = cargaInicial;
        mpb = new MaterialPropertyBlock();
    }

    void OnEnable() => Todos.Add(this);
    void OnDisable() => Todos.Remove(this);

    public void AgregarCalor(float grados)
    {
        if (Carbonizado || grados <= 0f) return;
        Temperatura += grados;
        if (!Ardiendo && Temperatura >= Ignicion) Encender();
    }

    /// <summary>Lo prende ya (cortocircuito, explosión, chispa).</summary>
    public void Encender(float intensidadInicial = 0.15f)
    {
        if (Ardiendo || Carbonizado) return;
        Ardiendo = true;
        Temperatura = Mathf.Max(Temperatura, Ignicion + 30f);
        Intensidad = Mathf.Max(Intensidad, intensidadInicial);
        tiempoArdiendo = 0f;
        fuego = SistemaFuego.CrearFuegoSobre(this);
        if (fuego != null) fuego.AlApagarseFuego += AlApagarse;
        SistemaFuego.Instancia.NotificarIgnicion(this);
    }

    void AlApagarse(Fuego f)
    {
        if (f != null) f.AlApagarseFuego -= AlApagarse;
        if (!Ardiendo) return;
        // Lo apagaron (extintor): se enfría, pero si el fuego de al lado sigue puede volver a prender.
        Ardiendo = false;
        Intensidad = 0f;
        Temperatura = 70f;
        if (f != null) Destroy(f.gameObject, 5f);
        fuego = null;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (Ardiendo)
        {
            tiempoArdiendo += dt;
            float fraccion = Carga / Mathf.Max(1f, cargaInicial);
            float objetivo = fraccion > 0.3f ? 1f : Mathf.Clamp01(fraccion / 0.3f);
            // crece en ~20 s, se debilita al final
            Intensidad = Mathf.MoveTowards(Intensidad, objetivo, dt / (objetivo > Intensidad ? 20f : 6f));
            Carga -= dt * (0.35f + Intensidad);
            Temperatura = Mathf.Max(Temperatura, Ignicion + 200f * Intensidad);
            Tenir(Mathf.Lerp(0.12f, 1f, Mathf.Clamp01(fraccion * 1.3f)));

            if (Intensidad > 0.7f)
            {
                tiempoIntenso += dt;
                if (tiempoIntenso > 35f + techosDerribados * 40f && techosDerribados < 3)
                {
                    techosDerribados++;
                    Bounds b = Limites;
                    Vector3 arriba = b.center;
                    if (CoordenadasFICCT.Listo) arriba.y = AmbientacionFICCT.AlturaTecho(Piso > 0 ? Piso : CoordenadasFICCT.PisoDeAltura(b.min.y));
                    CieloRaso.Derribar(arriba, 1.3f + techosDerribados * 0.5f);
                }
            }

            if (Carga <= 0f)
            {
                Ardiendo = false;
                Carbonizado = true;
                Intensidad = 0f;
                Tenir(0.1f);
                if (fuego != null)
                {
                    fuego.AlApagarseFuego -= AlApagarse;
                    fuego.ApagarSilencioso();
                    Destroy(fuego.gameObject, 8f);
                    fuego = null;
                }
                // los muebles de madera quemados ceden
                Rigidbody rb = GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.WakeUp();
                    rb.AddTorque(Random.insideUnitSphere * 1.5f, ForceMode.VelocityChange);
                }
            }
        }
        else if (Temperatura > 20f)
        {
            Temperatura = Mathf.Max(20f, Temperatura - (Temperatura - 20f) * 0.06f * dt - dt);
        }
    }

    void Tenir(float factor)
    {
        if (Mathf.Abs(factor - ultimoTinte) < 0.02f || renderers == null) return;
        ultimoTinte = factor;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                Color c = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : Color.white;
                Color quemado = Color.Lerp(new Color(0.05f, 0.04f, 0.035f), c, factor);
                r.GetPropertyBlock(mpb, i);
                mpb.SetColor("_BaseColor", quemado);
                mpb.SetColor("_Color", quemado);
                r.SetPropertyBlock(mpb, i);
            }
        }
    }
}

/// <summary>
/// Motor del incendio: el calor pasa de lo que arde a lo que está cerca (más si está arriba, casi nada a través de paredes),
/// el humo se acumula, los detectores de humo disparan la alarma y el cielo raso cede.
/// </summary>
public class SistemaFuego : MonoBehaviour
{
    static SistemaFuego instancia;
    public static SistemaFuego Instancia
    {
        get
        {
            if (instancia == null)
            {
                instancia = FindAnyObjectByType<SistemaFuego>();
                if (instancia == null) instancia = new GameObject("SistemaFuego").AddComponent<SistemaFuego>();
            }
            return instancia;
        }
    }

    /// <summary>Un detector de humo disparó la alarma (texto = dónde).</summary>
    public static event Action<string> AlDetectarHumo;
    /// <summary>Algo se prendió fuego.</summary>
    public static event Action<Combustible> AlEncenderse;

    const float Paso = 0.25f;
    float reloj;
    readonly List<Vector3> detectores = new List<Vector3>();
    readonly List<int> pisoDetector = new List<int>();
    float[] humoDetector = new float[0];
    readonly List<ZonaHumo> zonasHumo = new List<ZonaHumo>();
    bool alarmaDisparada;
    readonly Dictionary<Vector3Int, List<Combustible>> rejilla = new Dictionary<Vector3Int, List<Combustible>>();
    float proximaRejilla;
    const float Celda = 3f;
    AudioSource pitido;
    float proximoPitido;

    public static int Encendidos
    {
        get
        {
            int n = 0;
            foreach (Combustible c in Combustible.Todos) if (c.Ardiendo) n++;
            return n;
        }
    }

    void Awake()
    {
        instancia = this;
        pitido = gameObject.AddComponent<AudioSource>();
        pitido.spatialBlend = 1f;
        pitido.maxDistance = 25f;
        pitido.rolloffMode = AudioRolloffMode.Linear;
    }

    public void RegistrarDetectores(IEnumerable<Vector3> posiciones, IEnumerable<int> pisos)
    {
        detectores.Clear(); pisoDetector.Clear();
        detectores.AddRange(posiciones);
        pisoDetector.AddRange(pisos);
        humoDetector = new float[detectores.Count];
    }

    void Update()
    {
        reloj += Time.deltaTime;
        if (reloj < Paso) return;
        float dt = reloj;
        reloj = 0f;

        if (Time.time >= proximaRejilla) ReconstruirRejilla();

        // Fuentes de calor: lo que arde + fuegos sueltos (los del guion, sin combustible)
        List<(Vector3 pos, float radio, float potencia, int piso, Combustible propio)> fuentes = new List<(Vector3, float, float, int, Combustible)>();
        foreach (Combustible c in Combustible.Todos)
        {
            if (!c.Ardiendo) continue;
            Bounds b = c.Limites;
            fuentes.Add((b.center, c.Radio, c.Potencia * c.Intensidad, c.Piso, c));
        }
        foreach (Fuego f in Fuego.Activos)
        {
            if (f == null || !f.Encendido || f.GetComponentInParent<Combustible>() != null) continue;
            float esc = f.transform.lossyScale.x;
            float pot = (f.PuedeApagarse ? 55f : 140f) * Mathf.Clamp(esc, 0.6f, 3.5f) * Mathf.Max(0.3f, f.PorcentajeIntensidad);
            fuentes.Add((f.transform.position + Vector3.up * 0.6f, 0.6f * esc, pot, CoordenadasFICCT.Listo ? CoordenadasFICCT.PisoDeAltura(f.transform.position.y) : 0, null));
        }

        foreach (var src in fuentes)
        {
            float alcance = 2.2f + src.radio * 1.2f + src.potencia / 70f;
            int rx = Mathf.CeilToInt(alcance / Celda);
            Vector3Int c0 = Vector3Int.FloorToInt(src.pos / Celda);
            for (int x = -rx; x <= rx; x++)
                for (int y = -2; y <= 2; y++)
                    for (int z = -rx; z <= rx; z++)
                    {
                        if (!rejilla.TryGetValue(new Vector3Int(c0.x + x, c0.y + y, c0.z + z), out List<Combustible> lista)) continue;
                        foreach (Combustible obj in lista)
                        {
                            if (obj == null || obj == src.propio || obj.Ardiendo || obj.Carbonizado) continue;
                            Bounds bo = obj.Limites;
                            Vector3 delta = bo.center - src.pos;
                            float dy = delta.y;
                            Vector3 plano = new Vector3(delta.x, 0f, delta.z);
                            float d = Mathf.Max(0f, plano.magnitude - src.radio - obj.Radio);
                            if (d > alcance) continue;
                            // el calor sube: lo de arriba se calienta más, lo de abajo casi nada
                            float vertical = dy > 0.3f ? Mathf.Lerp(1.4f, 0.2f, Mathf.Clamp01((dy - 0.3f) / 3f)) : Mathf.Lerp(1f, 0.1f, Mathf.Clamp01(-dy / 1.5f));
                            float calor = src.potencia * vertical / (1f + d * d) * dt;
                            if (calor < 0.5f) continue;
                            if (d > 0.6f && Bloqueado(src.pos, bo.center, src.propio, obj)) calor *= 0.08f;
                            obj.AgregarCalor(calor);
                        }
                    }
        }

        ActualizarDetectores(fuentes, dt);
    }

    static bool Bloqueado(Vector3 a, Vector3 b, Combustible desde, Combustible hasta)
    {
        if (!Physics.Linecast(a, b, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (hit.rigidbody != null) return false; // muebles sueltos no frenan el calor
        if (desde != null && hit.transform.IsChildOf(desde.transform)) return false;
        if (hit.transform.IsChildOf(hasta.transform)) return false;
        return true;
    }

    void ReconstruirRejilla()
    {
        proximaRejilla = Time.time + 2f;
        rejilla.Clear();
        foreach (Combustible c in Combustible.Todos)
        {
            if (c == null || c.Carbonizado) continue;
            Vector3Int k = Vector3Int.FloorToInt(c.Limites.center / Celda);
            if (!rejilla.TryGetValue(k, out List<Combustible> l)) rejilla[k] = l = new List<Combustible>();
            l.Add(c);
        }
    }

    void ActualizarDetectores(List<(Vector3 pos, float radio, float potencia, int piso, Combustible propio)> fuentes, float dt)
    {
        if (detectores.Count == 0 || fuentes.Count == 0) return;
        for (int i = 0; i < detectores.Count; i++)
        {
            Vector3 det = detectores[i];
            float suma = 0f;
            foreach (var f in fuentes)
            {
                float dy = det.y - f.pos.y;
                if (dy < -0.5f || dy > 4.5f) continue;   // el humo sube hasta el techo del mismo piso
                Vector3 d = det - f.pos; d.y = 0f;
                float dist = d.magnitude;
                if (dist > 14f) continue;
                suma += (f.potencia / 60f) * Mathf.Clamp01(1f - dist / 14f);
            }
            humoDetector[i] = Mathf.Max(0f, humoDetector[i] + suma * dt - dt * 0.05f);

            if (humoDetector[i] > 6f)
            {
                // pitido local del detector
                if (Time.time > proximoPitido)
                {
                    proximoPitido = Time.time + 0.6f;
                    pitido.transform.position = det;
                    pitido.PlayOneShot(SonidosSintetizados.Pitido(), 0.5f);
                }
                if (!alarmaDisparada && humoDetector[i] > 14f)
                {
                    alarmaDisparada = true;
                    string lugar = CoordenadasFICCT.Listo ? $"{CoordenadasFICCT.PisoDeAltura(det.y)}.º piso" : "edificio";
                    AlDetectarHumo?.Invoke(lugar);
                    if (GestorEmergencia.Instancia != null && !GestorEmergencia.Instancia.EmergenciaIniciada)
                    {
                        GestorEmergencia.Instancia.IniciarEmergencia();
                    }
                }
            }
        }
    }

    public void NotificarIgnicion(Combustible c)
    {
        AlEncenderse?.Invoke(c);
        // El humo se junta bajo el techo: una zona de humo por foco (si no hay otra cerca en el mismo piso).
        Bounds b = c.Limites;
        foreach (ZonaHumo z in zonasHumo)
        {
            if (z == null) continue;
            Vector3 d = z.transform.position - b.center;
            if (Mathf.Abs(d.y) < 2.5f && new Vector2(d.x, d.z).magnitude < 7f) return;
        }
        float techo = CoordenadasFICCT.Listo ? AmbientacionFICCT.AlturaTecho(c.Piso > 0 ? c.Piso : CoordenadasFICCT.PisoDeAltura(b.min.y)) : b.min.y + 3f;
        float piso = techo - 3.55f * (CoordenadasFICCT.Listo ? CoordenadasFICCT.Escala : 1f);
        GameObject go = new GameObject("Humo_Incendio");
        go.transform.position = new Vector3(b.center.x, (piso + techo) * 0.5f, b.center.z);
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(5f, techo - piso, 5f);
        ZonaHumo zona = go.AddComponent<ZonaHumo>();
        zona.Configurar(3.5f, true, false);
        zona.ActivarZonaHumo();
        zonasHumo.Add(zona);
    }

    // ─────────────────────────────── API para el guion ───────────────────────────────

    /// <summary>Prende lo combustible más cercano al punto (cortocircuito, chispa). Devuelve cuántos.</summary>
    public static int EncenderCerca(Vector3 punto, float radio, int maximo = 2)
    {
        List<Combustible> cerca = new List<Combustible>();
        foreach (Combustible c in Combustible.Todos)
        {
            if (c == null || c.Ardiendo || c.Carbonizado) continue;
            if ((c.Limites.ClosestPoint(punto) - punto).magnitude <= radio) cerca.Add(c);
        }
        cerca.Sort((a, b) => (a.Limites.center - punto).sqrMagnitude.CompareTo((b.Limites.center - punto).sqrMagnitude));
        int n = 0;
        foreach (Combustible c in cerca)
        {
            if (n >= maximo) break;
            c.Encender(0.35f);
            n++;
        }
        return n;
    }

    /// <summary>Onda de calor (explosión): calienta lo que está en el radio.</summary>
    public static void OndaDeCalor(Vector3 punto, float radio, float grados)
    {
        foreach (Combustible c in Combustible.Todos.ToArray())
        {
            if (c == null) continue;
            float d = (c.Limites.ClosestPoint(punto) - punto).magnitude;
            if (d <= radio) c.AgregarCalor(grados * (1f - d / radio));
        }
    }

    public static bool HayFuegoCerca(Vector3 p, float radio)
    {
        foreach (Fuego f in Fuego.Activos)
        {
            if (f == null || !f.Encendido) continue;
            Vector3 d = f.transform.position - p;
            if (Mathf.Abs(d.y) < 2.5f && d.sqrMagnitude < radio * radio) return true;
        }
        return false;
    }

    /// <summary>Crea las llamas visibles sobre un objeto que se prendió.</summary>
    public static Fuego CrearFuegoSobre(Combustible c)
    {
        GameObject prefab = Resources.Load<GameObject>("FICCT/Fuego");
        if (prefab == null) return null;
        Bounds b = c.Limites;
        Vector3 pos = new Vector3(b.center.x, b.min.y + Mathf.Min(0.15f, b.size.y * 0.3f), b.center.z);
        GameObject go = Instantiate(prefab, pos, Quaternion.identity, c.transform);
        go.name = "Fuego_" + c.Nombre;
        Fuego fuego = go.GetComponent<Fuego>();
        float escala = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) * 0.85f, 0.45f, 2.4f);
        // compensa la escala del padre
        Vector3 padre = c.transform.lossyScale;
        fuego.ConfigurarCategoria(CategoriaTamanoFuego.PequenoApagable, escala, 30f);
        go.transform.localScale = new Vector3(escala / Mathf.Max(0.01f, padre.x), escala / Mathf.Max(0.01f, padre.y), escala / Mathf.Max(0.01f, padre.z));
        fuego.Encender();
        FuegoVisual vis = go.GetComponent<FuegoVisual>();
        if (vis != null) vis.Fuente = c;

        BoxCollider box = go.GetComponent<BoxCollider>();
        NavMeshObstacle obs = go.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box != null ? box.center : Vector3.up * 0.75f;
        obs.size = box != null ? box.size : new Vector3(1.2f, 1.5f, 1.2f);
        obs.carving = true;
        obs.carveOnlyStationary = true;
        return fuego;
    }
}

/// <summary>
/// Llamas, brasas y humo con partículas (reemplaza las partículas simples del prefab):
/// las llamas suben ondulando, las brasas vuelan, el humo negro sube y se esparce bajo el techo.
/// </summary>
public class FuegoVisual : MonoBehaviour
{
    public Combustible Fuente;
    Fuego fuego;
    ParticleSystem llamas, brasas, humo;
    float baseLlamas = 70f, baseBrasas = 12f, baseHumo = 9f;
    bool detenido;

    static Material matLlama, matHumo;
    static Texture2D texLlama, texHumo;

    void Awake()
    {
        fuego = GetComponent<Fuego>();
        Material baseAditivo = null, baseAlfa = null;
        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            if (pr != null && pr.sharedMaterial != null)
            {
                if (ps.name.Contains("Humo")) baseAlfa = pr.sharedMaterial; else baseAditivo = pr.sharedMaterial;
            }
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.gameObject.SetActive(false);
        }
        PrepararMateriales(baseAditivo, baseAlfa);

        float techo = transform.position.y + 3.2f;
        if (CoordenadasFICCT.Listo)
        {
            int piso = CoordenadasFICCT.PisoDeAltura(transform.position.y + 0.3f);
            techo = AmbientacionFICCT.Datos != null ? AmbientacionFICCT.AlturaTecho(piso) - 0.15f : transform.position.y + 3.2f;
        }

        llamas = CrearLlamas();
        brasas = CrearBrasas();
        humo = CrearHumo(techo);
    }

    void Update()
    {
        if (fuego == null) return;
        if (!fuego.Encendido)
        {
            if (!detenido)
            {
                detenido = true;
                llamas.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                brasas.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                ParticleSystem.EmissionModule eh = humo.emission;
                eh.rateOverTime = baseHumo * 0.4f;
                Invoke(nameof(PararHumo), 3f);
            }
            return;
        }
        if (detenido)
        {
            detenido = false;
            CancelInvoke(nameof(PararHumo));
            llamas.Play(); brasas.Play(); humo.Play();
        }
        float i = Fuente != null ? Mathf.Max(0.15f, Fuente.Intensidad) : Mathf.Max(0.35f, fuego.PorcentajeIntensidad);
        if (!fuego.PuedeApagarse) i = 1.2f;
        ParticleSystem.EmissionModule e = llamas.emission; e.rateOverTime = baseLlamas * i;
        ParticleSystem.EmissionModule b = brasas.emission; b.rateOverTime = baseBrasas * i;
        ParticleSystem.EmissionModule h = humo.emission; h.rateOverTime = baseHumo * (0.3f + i);
        ParticleSystem.MainModule m = llamas.main;
        m.startSizeMultiplier = Mathf.Lerp(0.45f, 1.0f, Mathf.Clamp01(i));
    }

    void PararHumo()
    {
        if (humo != null) humo.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    // ─────────────────────────────── Sistemas ───────────────────────────────

    ParticleSystem Nuevo(string nombre, Material mat)
    {
        GameObject go = new GameObject(nombre);
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        ParticleSystem.MainModule main = ps.main;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        return ps;
    }

    ParticleSystem CrearLlamas()
    {
        ParticleSystem ps = Nuevo("Llamas_Reales", matLlama);
        ParticleSystem.MainModule m = ps.main;
        m.loop = true;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.1f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.maxParticles = 400;
        m.startColor = Color.white;
        ParticleSystem.ShapeModule s = ps.shape;
        s.shapeType = ParticleSystemShapeType.Box;
        s.scale = new Vector3(0.8f, 0.15f, 0.8f);
        s.rotation = Vector3.zero;
        ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        v.y = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
        v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.7f, 0.22f), 0.25f),
                    new GradientColorKey(new Color(0.95f, 0.32f, 0.06f), 0.6f), new GradientColorKey(new Color(0.35f, 0.06f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.75f, 0.55f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.15f)));
        ParticleSystem.NoiseModule n = ps.noise;
        n.enabled = true;
        n.strength = 0.45f;
        n.frequency = 1.3f;
        n.scrollSpeed = 1.6f;
        n.quality = ParticleSystemNoiseQuality.Medium;
        ParticleSystem.RotationOverLifetimeModule r = ps.rotationOverLifetime;
        r.enabled = true;
        r.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = baseLlamas;
        ps.Play();
        return ps;
    }

    ParticleSystem CrearBrasas()
    {
        ParticleSystem ps = Nuevo("Brasas", matLlama);
        ParticleSystem.MainModule m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.3f), new Color(1f, 0.4f, 0.1f));
        m.maxParticles = 120;
        m.gravityModifier = -0.05f;
        ParticleSystem.ShapeModule s = ps.shape;
        s.shapeType = ParticleSystemShapeType.Cone;
        s.angle = 25f;
        s.radius = 0.35f;
        s.rotation = new Vector3(-90f, 0f, 0f);
        ParticleSystem.NoiseModule n = ps.noise;
        n.enabled = true;
        n.strength = 1.2f;
        n.frequency = 0.9f;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = baseBrasas;
        ps.Play();
        return ps;
    }

    ParticleSystem CrearHumo(float techo)
    {
        ParticleSystem ps = Nuevo("Humo_Real", matHumo);
        ps.transform.localPosition = Vector3.up * 0.6f;
        ParticleSystem.MainModule m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.09f, 0.085f, 0.08f, 0.85f), new Color(0.2f, 0.19f, 0.18f, 0.7f));
        m.maxParticles = 220;
        ParticleSystem.ShapeModule s = ps.shape;
        s.shapeType = ParticleSystemShapeType.Cone;
        s.angle = 12f;
        s.radius = 0.4f;
        s.rotation = new Vector3(-90f, 0f, 0f);
        ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 4.5f)));
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.15f), new GradientAlphaKey(0.55f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.NoiseModule n = ps.noise;
        n.enabled = true;
        n.strength = 0.5f;
        n.frequency = 0.35f;
        n.scrollSpeed = 0.3f;
        ParticleSystem.RotationOverLifetimeModule r = ps.rotationOverLifetime;
        r.enabled = true;
        r.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

        // El techo: el humo choca y se esparce a lo largo del cielo raso.
        GameObject plano = new GameObject("Techo_Humo");
        plano.transform.SetParent(transform, false);
        plano.transform.position = new Vector3(transform.position.x, techo, transform.position.z);
        plano.transform.rotation = Quaternion.Euler(180f, 0f, 0f);
        ParticleSystem.CollisionModule c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.Planes;
        c.SetPlane(0, plano.transform);
        c.dampen = 0.85f;
        c.bounce = 0f;
        c.lifetimeLoss = 0f;
        c.radiusScale = 0.3f;
        ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        v.y = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
        v.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = baseHumo;
        ps.Play();
        return ps;
    }

    // ─────────────────────────────── Materiales ───────────────────────────────

    static void PrepararMateriales(Material baseAditivo, Material baseAlfa)
    {
        if (matLlama != null && matHumo != null) return;
        texLlama = TexturaSuave(64, 1.6f, 0.55f);
        texHumo = TexturaSuave(64, 1f, 0.9f);
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        matLlama = baseAditivo != null ? new Material(baseAditivo) : CrearParticula(sh, true);
        matLlama.name = "Mat_Llama_Real";
        matLlama.SetTexture("_BaseMap", texLlama);
        matLlama.mainTexture = texLlama;
        matLlama.SetColor("_BaseColor", new Color(1f, 1f, 1f, 1f));
        matHumo = baseAlfa != null ? new Material(baseAlfa) : CrearParticula(sh, false);
        matHumo.name = "Mat_Humo_Real";
        matHumo.SetTexture("_BaseMap", texHumo);
        matHumo.mainTexture = texHumo;
        matHumo.SetColor("_BaseColor", Color.white);
    }

    static Material CrearParticula(Shader sh, bool aditivo)
    {
        Material m = new Material(sh);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", aditivo ? 2f : 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", aditivo ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3000;
        return m;
    }

    /// <summary>Mancha suave con ruido (alto = estira hacia arriba, para llamas).</summary>
    static Texture2D TexturaSuave(int n, float alargar, float dureza)
    {
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Tex_Particula" };
        float semilla = Random.value * 50f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = ((y + 0.5f) / n * 2f - 1f) / alargar;
                float r = Mathf.Sqrt(u * u + v * v);
                float ruido = Mathf.PerlinNoise(x * 0.12f + semilla, y * 0.12f + semilla) * 0.5f + Mathf.PerlinNoise(x * 0.3f + semilla, y * 0.3f) * 0.25f;
                float a = Mathf.Clamp01(1f - r) ;
                a = Mathf.Pow(a, dureza) * Mathf.Lerp(0.6f, 1.15f, ruido);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
            }
        t.Apply(true);
        return t;
    }
}
