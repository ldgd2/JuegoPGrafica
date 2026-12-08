using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Humo que se propaga de verdad por el edificio. Cada piso es una grilla de celdas de 2 m;
/// lo que arde inyecta humo en su celda, el humo pasa a las celdas vecinas si no hay una pared en medio
/// (puertas y pasillos sí, muros no) y sube por las escaleras al piso de arriba.
/// El humo se acumula bajo el cielo raso y la capa baja a medida que se llena: quien tenga la cabeza
/// dentro de la capa se asfixia (agacharse ayuda). Con mucho humo se ve muy poco.
/// </summary>
public class SistemaHumo : MonoBehaviour
{
    static SistemaHumo instancia;
    public static SistemaHumo Instancia
    {
        get
        {
            if (instancia == null)
            {
                instancia = FindAnyObjectByType<SistemaHumo>();
                if (instancia == null) instancia = new GameObject("SistemaHumo").AddComponent<SistemaHumo>();
            }
            return instancia;
        }
    }

    // Grilla en coordenadas de Blender (planta del edificio)
    const float Celda = 2f;
    const float X0 = -28f, X1 = 28f, Y0 = -50f, Y1 = 50f;
    const int Pisos = 4;
    const float AltoTecho = 3.55f;
    const float Paso = 0.25f;

    int nx, ny;
    float[,,] dens, aux;
    bool[,,] valida;
    bool[,,] abiertoX, abiertoY;     // conexión con la celda (i+1, j) y (i, j+1)
    bool[,,] escalera;
    public bool Listo { get; private set; }

    float reloj, relojDano, relojVisual;
    readonly List<SaludNPC> npcs = new List<SaludNPC>();
    float proximaListaNpc;
    SaludJugador saludJugador;
    ParticleSystem[] visual;

    // Niebla original de la escena (se restaura cuando no hay humo)
    bool nieblaOriginal;
    Color colorNieblaOriginal;
    float densidadNieblaOriginal;
    FogMode modoNieblaOriginal;
    float nieblaActual;

    static readonly float[] zPiso = { CoordenadasFICCT.PisoP1, CoordenadasFICCT.PisoP2, CoordenadasFICCT.PisoP3, CoordenadasFICCT.PisoP4 };

    // Cajas de las escaleras (el humo sube por ahí)
    static readonly Rect escPrincipal = Rect.MinMaxRect(-26.5f, -44.8f, -2.5f, -27.1f);
    static readonly Rect escEmergencia = Rect.MinMaxRect(15.2f, 18f, 27.2f, 35.6f);

    void Awake()
    {
        instancia = this;
        nieblaOriginal = RenderSettings.fog;
        colorNieblaOriginal = RenderSettings.fogColor;
        densidadNieblaOriginal = RenderSettings.fogDensity;
        modoNieblaOriginal = RenderSettings.fogMode;
    }

    /// <summary>Calcula qué celdas están dentro del edificio y cuáles se conectan (varios cuadros).</summary>
    public void Inicializar()
    {
        if (Listo || !CoordenadasFICCT.Listo) return;
        StartCoroutine(Construir());
    }

    IEnumerator Construir()
    {
        nx = Mathf.CeilToInt((X1 - X0) / Celda);
        ny = Mathf.CeilToInt((Y1 - Y0) / Celda);
        dens = new float[Pisos, nx, ny];
        aux = new float[Pisos, nx, ny];
        valida = new bool[Pisos, nx, ny];
        abiertoX = new bool[Pisos, nx, ny];
        abiertoY = new bool[Pisos, nx, ny];
        escalera = new bool[Pisos, nx, ny];
        Physics.SyncTransforms();
        float t0 = Time.realtimeSinceStartup;

        for (int p = 0; p < Pisos; p++)
        {
            float z = zPiso[p];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    Vector2 c = Centro(i, j);
                    bool esc = escPrincipal.Contains(c) || escEmergencia.Contains(c);
                    escalera[p, i, j] = esc;
                    if (esc) { valida[p, i, j] = true; continue; }
                    Vector3 desde = CoordenadasFICCT.B(c.x, c.y, z + 1.2f);
                    Vector3 hasta = CoordenadasFICCT.B(c.x, c.y, z - 0.6f);
                    valida[p, i, j] = Bloquea(desde, hasta);
                }
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    if (!valida[p, i, j]) continue;
                    if (i + 1 < nx && valida[p, i + 1, j]) abiertoX[p, i, j] = Pasa(p, Centro(i, j), Centro(i + 1, j));
                    if (j + 1 < ny && valida[p, i, j + 1]) abiertoY[p, i, j] = Pasa(p, Centro(i, j), Centro(i, j + 1));
                }
            yield return null;
        }

        visual = new ParticleSystem[Pisos];
        for (int p = 0; p < Pisos; p++) visual[p] = CrearVisual(p);
        Listo = true;
        Debug.Log($"SistemaHumo: grilla {nx}x{ny}x{Pisos} lista ({(Time.realtimeSinceStartup - t0) * 1000f:0} ms).");
    }

    Vector2 Centro(int i, int j) => new Vector2(X0 + (i + 0.5f) * Celda, Y0 + (j + 0.5f) * Celda);

    /// <summary>El humo pasa entre dos celdas si a 1 m o a 2 m de altura no hay un muro (en ningún sentido).</summary>
    bool Pasa(int p, Vector2 a, Vector2 b)
    {
        float z = zPiso[p];
        foreach (float h in new[] { 1.0f, 2.1f })
        {
            Vector3 pa = CoordenadasFICCT.B(a.x, a.y, z + h), pb = CoordenadasFICCT.B(b.x, b.y, z + h);
            if (!Bloquea(pa, pb) && !Bloquea(pb, pa)) return true;
        }
        return false;
    }

    static readonly RaycastHit[] golpes = new RaycastHit[16];

    /// <summary>¿Hay algo fijo (muro, piso, mueble fijo) entre a y b? Ignora puertas, personas, muebles sueltos y el cielo raso.</summary>
    static bool Bloquea(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        int n = Physics.RaycastNonAlloc(a, d.normalized, golpes, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++)
        {
            Collider c = golpes[k].collider;
            if (c == null || c.attachedRigidbody != null || c is CharacterController) continue;
            string nom = c.gameObject.name;
            if (nom.StartsWith("Puerta_") || nom.StartsWith("CieloRaso") || nom.StartsWith("Vidrio_")) continue;
            return true;
        }
        return false;
    }

    // ─────────────────────────────── Consultas ───────────────────────────────

    bool Indice(Vector3 mundo, out int p, out int i, out int j)
    {
        p = i = j = 0;
        if (!Listo) return false;
        Vector3 b = CoordenadasFICCT.ABlender(mundo);
        p = CoordenadasFICCT.PisoDeZ(b.z + 0.3f) - 1;
        i = Mathf.FloorToInt((b.x - X0) / Celda);
        j = Mathf.FloorToInt((b.y - Y0) / Celda);
        return p >= 0 && p < Pisos && i >= 0 && i < nx && j >= 0 && j < ny;
    }

    /// <summary>Cuánto humo hay en ese lugar (0 = nada, 1 = la capa llega casi al piso).</summary>
    public float Densidad(Vector3 mundo)
    {
        if (dens == null || !Indice(mundo, out int p, out int i, out int j)) return 0f;
        return dens[p, i, j];
    }

    /// <summary>Altura (mundo) del borde inferior de la capa de humo en ese lugar.</summary>
    public float AlturaCapa(Vector3 mundo)
    {
        if (dens == null || !Indice(mundo, out int p, out int i, out int j)) return float.MaxValue;
        float d = Mathf.Min(1f, dens[p, i, j]);
        float bajo = AltoTecho - d * (AltoTecho - 0.35f);
        return CoordenadasFICCT.B(0f, 0f, zPiso[p] + bajo).y;
    }

    /// <summary>¿Qué tan metida está la cabeza en el humo? (0..1)</summary>
    public float Exposicion(Vector3 pies, float alturaCabeza)
    {
        float d = Densidad(pies);
        if (d < 0.03f) return 0f;
        float capa = AlturaCapa(pies);
        float dentro = Mathf.Clamp01((pies.y + alturaCabeza - capa) / 0.6f + 0.15f);
        return dentro * Mathf.Clamp01(d * 1.3f);
    }

    /// <summary>Suelta humo en un punto (explosión, cortocircuito, fuego del guion).</summary>
    public void Agregar(Vector3 mundo, float cantidad)
    {
        if (dens == null || valida == null || !Indice(mundo, out int p, out int i, out int j)) return;
        // si cae en una celda no válida (muro), buscamos una vecina
        if (!valida[p, i, j])
        {
            for (int r = 1; r <= 2 && !valida[p, i, j]; r++)
                for (int di = -r; di <= r; di++)
                    for (int dj = -r; dj <= r; dj++)
                    {
                        int a = i + di, b = j + dj;
                        if (a >= 0 && a < nx && b >= 0 && b < ny && valida[p, a, b]) { i = a; j = b; goto listo; }
                    }
            return;
        }
        listo:
        dens[p, i, j] = Mathf.Min(1.4f, dens[p, i, j] + cantidad);
    }

    // ─────────────────────────────── Simulación ───────────────────────────────

    void Update()
    {
        // Si Unity recompila los scripts con el juego en marcha, las grillas (arreglos de varias dimensiones)
        // se pierden pero "Listo" queda en true: se vuelven a construir en vez de fallar en cada consulta.
        if (Listo && (dens == null || aux == null || valida == null || abiertoX == null || abiertoY == null || escalera == null))
        {
            Listo = false;
            if (CoordenadasFICCT.Listo) StartCoroutine(Construir());
            return;
        }
        if (!Listo) return;
        if (CamaraMuertes.Activa)
        {
            // La cámara de muertes necesita ver la escena: sin niebla ni nubes encima.
            if (visual != null) foreach (ParticleSystem ps in visual) if (ps != null && ps.particleCount > 0) ps.Clear();
            nieblaActual = 0f;
            RenderSettings.fog = nieblaOriginal;
            RenderSettings.fogColor = colorNieblaOriginal;
            RenderSettings.fogDensity = densidadNieblaOriginal;
            RenderSettings.fogMode = modoNieblaOriginal;
            return;
        }
        reloj += Time.deltaTime;
        relojDano += Time.deltaTime;
        relojVisual += Time.deltaTime;
        if (reloj >= Paso)
        {
            float dt = reloj;
            reloj = 0f;
            Inyectar(dt);
            Difundir(dt);
        }
        if (relojDano >= 0.25f)
        {
            AplicarDano(relojDano);
            relojDano = 0f;
        }
        if (relojVisual >= 0.3f)
        {
            Emitir();
            relojVisual = 0f;
        }
        ActualizarNiebla();
    }

    void Inyectar(float dt)
    {
        foreach (Combustible c in Combustible.Todos)
        {
            if (c == null || !c.Ardiendo) continue;
            Agregar(c.Limites.center, c.Potencia * Mathf.Max(0.2f, c.Intensidad) * 0.0028f * dt);
        }
        foreach (Fuego f in Fuego.Activos)
        {
            if (f == null || !f.Encendido || f.GetComponentInParent<Combustible>() != null) continue;
            float esc = Mathf.Clamp(f.transform.lossyScale.x, 0.5f, 3.5f);
            Agregar(f.transform.position + Vector3.up * 0.5f, (f.PuedeApagarse ? 0.05f : 0.16f) * esc * dt);
        }
    }

    void Difundir(float dt)
    {
        float alfa = Mathf.Clamp(0.9f * dt, 0f, 0.22f);       // fracción que se reparte a vecinos por paso
        float subida = 0.35f * dt;                            // por la escalera al piso de arriba
        float perdida = 0.004f * dt;                          // ventilación / fugas
        for (int p = 0; p < Pisos; p++)
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    if (!valida[p, i, j]) { aux[p, i, j] = 0f; continue; }
                    float d = dens[p, i, j];
                    float flujo = 0f;
                    if (i + 1 < nx && abiertoX[p, i, j]) flujo += dens[p, i + 1, j] - d;
                    if (i > 0 && abiertoX[p, i - 1, j]) flujo += dens[p, i - 1, j] - d;
                    if (j + 1 < ny && abiertoY[p, i, j]) flujo += dens[p, i, j + 1] - d;
                    if (j > 0 && abiertoY[p, i, j - 1]) flujo += dens[p, i, j - 1] - d;
                    float nd = d + alfa * flujo - perdida;
                    // sube por las escaleras
                    if (escalera[p, i, j])
                    {
                        if (p + 1 < Pisos) nd -= d * subida;
                        if (p > 0) nd += dens[p - 1, i, j] * subida;
                    }
                    aux[p, i, j] = Mathf.Clamp(nd, 0f, 1.4f);
                }
        float[,,] t = dens; dens = aux; aux = t;
    }

    // ─────────────────────────────── Daño ───────────────────────────────

    void AplicarDano(float dt)
    {
        // Jugador
        if (saludJugador == null) saludJugador = FindAnyObjectByType<SaludJugador>();
        SaludJugador sj = saludJugador;
        Camera cam = Camera.main;
        if (sj != null && sj.EstaVivo && cam != null)
        {
            Vector3 pies = sj.transform.position;
            float cabeza = cam.transform.position.y - pies.y;
            float e = Exposicion(pies, cabeza);
            if (e > 0.02f) sj.RecibirDano(new InfoDano((3f + 17f * e) * e * dt, TipoDano.Humo, gameObject));
        }

        // Personas
        if (Time.time >= proximaListaNpc)
        {
            proximaListaNpc = Time.time + 2f;
            npcs.Clear();
            npcs.AddRange(FindObjectsByType<SaludNPC>());
        }
        foreach (SaludNPC s in npcs)
        {
            if (s == null || !s.EstaVivo) continue;
            PersonaAnimada pa = PersonaAnimada.De(s);
            float alto = pa != null && (pa.Tendido || pa.Sentado) ? (pa.Tendido ? 0.35f : 1.15f) : 1.6f;
            float e = Exposicion(s.transform.position, alto);
            if (e <= 0.02f) continue;
            s.RecibirDano(new InfoDano((3f + 15f * e) * e * dt, TipoDano.Humo, gameObject));
            if (pa != null && Random.value < 0.12f * e) pa.Toser();
        }
    }

    // ─────────────────────────────── Visual ───────────────────────────────

    void ActualizarNiebla()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 ojos = cam.transform.position;
        float d = Densidad(ojos);
        float objetivo = 0f;
        if (d > 0.02f)
        {
            bool dentro = ojos.y > AlturaCapa(ojos) - 0.2f;
            objetivo = dentro ? Mathf.Lerp(0.03f, 0.32f, Mathf.Clamp01(d)) : Mathf.Lerp(0.004f, 0.03f, Mathf.Clamp01(d));
        }
        nieblaActual = Mathf.MoveTowards(nieblaActual, objetivo, Time.deltaTime * 0.25f);
        if (nieblaActual > 0.001f)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.16f, 0.155f, 0.15f);
            RenderSettings.fogDensity = nieblaActual;
        }
        else if (RenderSettings.fog != nieblaOriginal || RenderSettings.fogDensity != densidadNieblaOriginal)
        {
            RenderSettings.fog = nieblaOriginal;
            RenderSettings.fogColor = colorNieblaOriginal;
            RenderSettings.fogDensity = densidadNieblaOriginal;
            RenderSettings.fogMode = modoNieblaOriginal;
        }
    }

    ParticleSystem CrearVisual(int p)
    {
        GameObject go = new GameObject($"Humo_Visual_P{p + 1}");
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule m = ps.main;
        m.loop = true;
        m.playOnAwake = false;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 3500;
        m.startLifetime = 3.2f;
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = 0f;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.enabled = false;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.RotationOverLifetimeModule r = ps.rotationOverLifetime;
        r.enabled = true;
        r.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = FuegoVisual.MaterialHumo;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.sortMode = ParticleSystemSortMode.Distance;
        ps.Play();
        return ps;
    }

    /// <summary>Nubes de humo en las celdas con humo cerca del jugador (pisos vecinos incluidos).</summary>
    void Emitir()
    {
        Camera cam = Camera.main;
        if (cam == null || visual == null) return;
        Vector3 bj = CoordenadasFICCT.ABlender(cam.transform.position);
        int pj = CoordenadasFICCT.PisoDeZ(bj.z) - 1;
        float escala = CoordenadasFICCT.Escala;
        const float radio = 34f;
        for (int p = Mathf.Max(0, pj - 1); p <= Mathf.Min(Pisos - 1, pj + 1); p++)
        {
            ParticleSystem ps = visual[p];
            int i0 = Mathf.Max(0, Mathf.FloorToInt((bj.x - radio - X0) / Celda)), i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((bj.x + radio - X0) / Celda));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((bj.y - radio - Y0) / Celda)), j1 = Mathf.Min(ny - 1, Mathf.FloorToInt((bj.y + radio - Y0) / Celda));
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j1; j++)
                {
                    float d = dens[p, i, j];
                    if (d < 0.04f || !valida[p, i, j]) continue;
                    if (Random.value > Mathf.Min(1f, d * 1.6f) * 0.45f) continue;
                    Vector2 c = Centro(i, j) + Random.insideUnitCircle * Celda * 0.5f;
                    float dm = Mathf.Min(1f, d);
                    float bajo = AltoTecho - dm * (AltoTecho - 0.35f);
                    float z = zPiso[p] + Random.Range(bajo, AltoTecho - 0.15f);
                    ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
                    {
                        position = CoordenadasFICCT.B(c.x, c.y, z),
                        velocity = new Vector3(Random.Range(-0.15f, 0.15f), Random.Range(-0.03f, 0.05f), Random.Range(-0.15f, 0.15f)),
                        startSize = Random.Range(2.4f, 3.8f) * (0.6f + 0.4f * dm) * escala,
                        startLifetime = Random.Range(2.6f, 3.6f),
                        rotation = Random.Range(0f, 360f),
                        startColor = new Color(0.13f, 0.125f, 0.12f, Mathf.Lerp(0.22f, 0.7f, dm)),
                    };
                    ps.Emit(ep, 1);
                }
        }
    }
}
