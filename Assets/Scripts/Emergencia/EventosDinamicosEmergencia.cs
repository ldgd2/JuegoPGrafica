using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Da dinamismo al edificio FICCT durante la emergencia:
/// - Antes de la alarma reparte sillas y cajas sueltas en los 4 pisos (se pueden agarrar con [F] y lanzar).
/// - Tras la alarma, cada cierto tiempo ocurre un evento cerca del jugador:
///   lámparas que se descuelgan y caen, desprendimiento del cielo raso (escombros que hieren y se pueden lanzar),
///   ventanas que estallan por el calor del fuego y chispazos en paneles eléctricos.
/// - Una vez por simulacro ocurre un derrumbe grande que bloquea el pasillo (NavMeshObstacle con carve),
///   que se puede despejar a tubazos o lanzándole objetos.
/// </summary>
public class EventosDinamicosEmergencia : MonoBehaviour
{
    [Header("Objetos sueltos (antes de la alarma)")]
    [SerializeField] bool generarObjetosSueltos = true;
    [SerializeField] int sillasPorPiso = 6;
    [SerializeField] int cajasPorPiso = 3;

    [Header("Eventos durante la emergencia")]
    [SerializeField] float segundosHastaPrimerEvento = 8f;
    [SerializeField] Vector2 intervaloEntreEventos = new Vector2(10f, 20f);
    [SerializeField] float radioBusquedaCercaJugador = 16f;

    [Header("Derrumbe grande (bloquea ruta)")]
    [SerializeField] bool habilitarDerrumbeGrande = true;
    [SerializeField] float segundosHastaDerrumbeGrande = 45f;

    readonly List<Transform> luminarias = new List<Transform>();
    readonly List<Transform> paneles = new List<Transform>();
    readonly List<Collider> losas = new List<Collider>();

    Transform jugador;
    ControladorPrimeraPersona controladorJugador;
    bool emergenciaEnCurso;

    /// <summary>El modo historia controla su propio derrumbe en la escalera principal.</summary>
    public bool HabilitarDerrumbeGrande { get => habilitarDerrumbeGrande; set => habilitarDerrumbeGrande = value; }

    /// <summary>Provoca ahora mismo un desprendimiento de techo cerca del jugador.</summary>
    public bool ForzarDesprendimientoCerca() => jugador != null && IntentarDesprendimientoTecho();

    /// <summary>Hace caer ahora mismo una lámpara cercana al jugador.</summary>
    public bool ForzarCaidaLuminaria() => jugador != null && IntentarCaidaLuminaria();

    void Awake()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n.StartsWith("Luminaria_Normal_")) luminarias.Add(t);
            else if (n.StartsWith("Panel_Electrico_")) paneles.Add(t);
        }
    }

    void OnEnable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal += AlIniciarEmergencia;
    }

    void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= AlIniciarEmergencia;
    }

    IEnumerator Start()
    {
        controladorJugador = FindAnyObjectByType<ControladorPrimeraPersona>();
        jugador = controladorJugador != null ? controladorJugador.transform : null;

        // Esperamos un paso de física para que los MeshColliders recién creados estén listos.
        yield return new WaitForFixedUpdate();

        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            string n = c.gameObject.name;
            if (n.Contains("Losa") || n.Contains("Piso_Laboratorio"))
            {
                losas.Add(c);
            }
        }

        if (generarObjetosSueltos)
        {
            GenerarObjetosSueltos();
        }

        if (GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            AlIniciarEmergencia();
        }
    }

    void AlIniciarEmergencia()
    {
        if (emergenciaEnCurso || !isActiveAndEnabled)
        {
            return;
        }
        emergenciaEnCurso = true;
        StartCoroutine(BucleEventos());
        if (habilitarDerrumbeGrande)
        {
            StartCoroutine(DerrumbeGrandeProgramado());
        }
    }

    // ───────────────────────────── Objetos sueltos ─────────────────────────────

    void GenerarObjetosSueltos()
    {
        Transform contenedor = new GameObject("ObjetosSueltos_Lanzables").transform;
        int total = 0;

        // Las losas están partidas en muchos bloques destructibles: se agrupan por piso (altura)
        // para repartir la cantidad POR PISO y no por cada pedazo.
        Dictionary<int, List<Collider>> porPiso = new Dictionary<int, List<Collider>>();
        foreach (Collider c in losas)
        {
            if (c == null) continue;
            int clave = Mathf.RoundToInt(c.bounds.max.y * 2f);
            if (!porPiso.TryGetValue(clave, out List<Collider> lista))
            {
                lista = new List<Collider>();
                porPiso[clave] = lista;
            }
            lista.Add(c);
        }

        foreach (List<Collider> piso in porPiso.Values)
        {
            int sillas = 0, cajas = 0;
            for (int intento = 0; intento < 120 && (sillas < sillasPorPiso || cajas < cajasPorPiso); intento++)
            {
                Collider losa = piso[Random.Range(0, piso.Count)];
                if (!BuscarPuntoLibreSobre(losa, out Vector3 punto))
                {
                    continue;
                }

                if (sillas < sillasPorPiso)
                {
                    ObjetoLanzable.CrearSilla(punto + Vector3.up * 0.05f, contenedor);
                    sillas++;
                }
                else
                {
                    ObjetoLanzable caja = ObjetoLanzable.CrearPrimitivo(
                        "caja de cartón", PrimitiveType.Cube, punto + Vector3.up * 0.3f,
                        new Vector3(0.5f, 0.45f, 0.4f), new Color(0.72f, 0.56f, 0.36f), 4f, contenedor);
                    caja.Configurar("caja con archivos", 2f);
                    cajas++;
                }
                total++;
            }
        }

        Debug.Log($"EventosDinamicos: {total} objetos lanzables repartidos en {porPiso.Count} pisos ({losas.Count} pedazos de losa).");
    }

    bool BuscarPuntoLibreSobre(Collider losa, out Vector3 punto)
    {
        Bounds b = losa.bounds;
        Vector3 origen = new Vector3(
            Random.Range(b.min.x + 1f, b.max.x - 1f),
            b.max.y + 1.6f,
            Random.Range(b.min.z + 1f, b.max.z - 1f));

        punto = Vector3.zero;
        if (!Physics.Raycast(origen, Vector3.down, out RaycastHit hit, 2.5f, ~0, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        // Solo sobre el piso (no encima de mesas, escaleras ni mobiliario).
        if (hit.collider != losa || hit.normal.y < 0.9f)
        {
            return false;
        }

        // Espacio libre alrededor (sin paredes ni muebles).
        if (Physics.CheckBox(hit.point + Vector3.up * 0.6f, new Vector3(0.45f, 0.5f, 0.45f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        punto = hit.point;
        return true;
    }

    // ───────────────────────────── Bucle de eventos ─────────────────────────────

    IEnumerator BucleEventos()
    {
        yield return new WaitForSeconds(segundosHastaPrimerEvento);

        while (true)
        {
            if (GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.SimulacroFinalizado)
            {
                yield break;
            }

            if (jugador != null)
            {
                bool ok = false;
                int eleccion = Random.Range(0, 4);
                for (int i = 0; i < 4 && !ok; i++)
                {
                    switch ((eleccion + i) % 4)
                    {
                        case 0: ok = IntentarCaidaLuminaria(); break;
                        case 1: ok = IntentarDesprendimientoTecho(); break;
                        case 2: ok = IntentarVentanaEstallaPorCalor(); break;
                        case 3: ok = IntentarChispazoPanel(); break;
                    }
                }
            }

            yield return new WaitForSeconds(Random.Range(intervaloEntreEventos.x, intervaloEntreEventos.y));
        }
    }

    float AlturaSueloJugador()
    {
        if (Physics.Raycast(jugador.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point.y;
        }
        return jugador.position.y;
    }

    bool MismoPiso(Vector3 p, float sueloJugador)
    {
        return p.y > sueloJugador && p.y - sueloJugador < 4.5f;
    }

    // 1) Lámpara que se descuelga y cae
    bool IntentarCaidaLuminaria()
    {
        float suelo = AlturaSueloJugador();
        List<Transform> candidatas = new List<Transform>();
        foreach (Transform l in luminarias)
        {
            if (l == null || l.GetComponent<Rigidbody>() != null) continue;
            float d = Vector3.Distance(Flat(l.position), Flat(jugador.position));
            if (d > 2f && d < radioBusquedaCercaJugador && MismoPiso(l.position, suelo))
            {
                candidatas.Add(l);
            }
        }

        if (candidatas.Count == 0) return false;
        StartCoroutine(CaerLuminaria(candidatas[Random.Range(0, candidatas.Count)]));
        return true;
    }

    IEnumerator CaerLuminaria(Transform lampara)
    {
        Light luz = lampara.GetComponentInChildren<Light>(true);
        bool estabaEncendida = luz != null && luz.enabled;

        // Parpadeo y chispas antes de caer (aviso para el jugador).
        GenerarChispas(lampara.position, 8);
        for (int i = 0; i < 6; i++)
        {
            if (luz != null) luz.enabled = !luz.enabled;
            lampara.localRotation *= Quaternion.Euler(Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f));
            yield return new WaitForSeconds(0.12f);
        }
        if (luz != null) luz.enabled = estabaEncendida;

        lampara.SetParent(null, true);
        MeshFilter mf = lampara.GetComponent<MeshFilter>();
        BoxCollider box = lampara.GetComponent<BoxCollider>();
        if (box == null)
        {
            box = lampara.gameObject.AddComponent<BoxCollider>();
            if (mf != null && mf.sharedMesh != null)
            {
                box.center = mf.sharedMesh.bounds.center;
                box.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.05f);
            }
        }

        Rigidbody rb = lampara.gameObject.AddComponent<Rigidbody>();
        rb.mass = 6f;
        rb.AddTorque(Random.insideUnitSphere * 3f, ForceMode.VelocityChange);
        ObjetoLanzable lanzable = lampara.gameObject.AddComponent<ObjetoLanzable>();
        lanzable.Configurar("lámpara caída", 1.6f);

        Sacudir(lampara.position, 2.5f, 0.4f);
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Cuidado! Se descolgó una lámpara del techo.",
            TipoIndicacion.Advertencia,
            2.5f);
    }

    // 2) Se desprende parte del cielo raso: escombros que caen
    bool IntentarDesprendimientoTecho()
    {
        if (!BuscarPuntoCercaJugador(3f, 7f, out Vector3 suelo, out float alturaTecho))
        {
            return false;
        }

        Transform contenedor = new GameObject("Desprendimiento_Techo").transform;
        int piezas = Random.Range(4, 8);
        for (int i = 0; i < piezas; i++)
        {
            Vector3 pos = suelo + new Vector3(Random.Range(-0.9f, 0.9f), alturaTecho - 0.3f, Random.Range(-0.9f, 0.9f));
            Vector3 escala = new Vector3(Random.Range(0.25f, 0.6f), Random.Range(0.12f, 0.25f), Random.Range(0.25f, 0.6f));
            ObjetoLanzable trozo = ObjetoLanzable.CrearPrimitivo(
                "trozo de concreto", PrimitiveType.Cube, pos, escala,
                new Color(0.62f, 0.62f, 0.60f), Random.Range(4f, 9f), contenedor);
            trozo.transform.rotation = Random.rotation;
        }

        GenerarPolvo(suelo + Vector3.up * (alturaTecho - 0.3f), 14);
        Sacudir(suelo, 4f, 0.6f);
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Se está desprendiendo el techo! Aléjate de la zona.",
            TipoIndicacion.PeligroCritico,
            3f);
        return true;
    }

    // 3) Una ventana cerca de un fuego activo estalla por el calor
    bool IntentarVentanaEstallaPorCalor()
    {
        Fuego[] fuegos = FindObjectsByType<Fuego>();
        VentanaRompible[] ventanas = FindObjectsByType<VentanaRompible>();
        List<VentanaRompible> candidatas = new List<VentanaRompible>();

        foreach (VentanaRompible v in ventanas)
        {
            if (v == null || !v.EstaVivo) continue;
            foreach (Fuego f in fuegos)
            {
                if (f != null && f.Encendido && Vector3.Distance(v.transform.position, f.transform.position) < 9f)
                {
                    candidatas.Add(v);
                    break;
                }
            }
        }

        if (candidatas.Count == 0) return false;
        VentanaRompible elegida = candidatas[Random.Range(0, candidatas.Count)];
        elegida.RecibirDano(new InfoDano(999f, TipoDano.Derrumbe, gameObject, true, elegida.transform.position, -elegida.transform.forward));
        Sacudir(elegida.transform.position, 1.5f, 0.25f);
        return true;
    }

    // 4) Chispazo en un panel eléctrico
    bool IntentarChispazoPanel()
    {
        float suelo = AlturaSueloJugador();
        foreach (Transform p in paneles)
        {
            if (p != null && MismoPiso(p.position, suelo) &&
                Vector3.Distance(p.position, jugador.position) < radioBusquedaCercaJugador)
            {
                GenerarChispas(p.position, 18);
                StartCoroutine(Destello(p.position, new Color(0.6f, 0.8f, 1f), 6f, 0.25f));

                if (Vector3.Distance(p.position, jugador.position) < 1.8f)
                {
                    SaludJugador salud = jugador.GetComponent<SaludJugador>();
                    if (salud != null) salud.RecibirDano(new InfoDano(8f, TipoDano.Fuego, p.gameObject));
                }

                GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                    "¡Cortocircuito en el panel eléctrico!",
                    TipoIndicacion.Advertencia,
                    2.2f);
                return true;
            }
        }
        return false;
    }

    // 5) Derrumbe grande: bloquea el paso hasta que el jugador lo despeje
    IEnumerator DerrumbeGrandeProgramado()
    {
        yield return new WaitForSeconds(segundosHastaDerrumbeGrande);

        for (int intento = 0; intento < 20; intento++)
        {
            if (GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.SimulacroFinalizado)
            {
                yield break;
            }

            if (jugador != null && BuscarPuntoCercaJugador(5f, 9f, out Vector3 suelo, out float alturaTecho))
            {
                Vector3 haciaJugador = Flat(jugador.position) - Flat(suelo);
                Quaternion rot = haciaJugador.sqrMagnitude > 0.01f ? Quaternion.LookRotation(haciaJugador.normalized) : Quaternion.identity;
                CrearDerrumbeBloqueante(suelo, alturaTecho, rot, 3.4f, true);
                yield break;
            }
            yield return new WaitForSeconds(3f);
        }
    }

    /// <summary>
    /// Crea un montón de escombros que bloquea el paso (NavMeshObstacle con carve) y que se puede
    /// destruir con el tubo o lanzándole objetos. 'rotacion': su eje local X es el ancho del bloqueo.
    /// </summary>
    public GameObject CrearDerrumbeBloqueante(Vector3 suelo, float alturaTecho, Quaternion rotacion, float ancho, bool avisar)
    {
        GameObject raiz = new GameObject("Derrumbe_Bloqueo");
        raiz.transform.position = suelo;
        raiz.transform.rotation = rotacion;
        float medio = ancho * 0.5f;

        // Montón de escombros (visual)
        Color gris = new Color(0.55f, 0.54f, 0.52f);
        int cantidadTrozos = Mathf.RoundToInt(4f * ancho);
        for (int i = 0; i < cantidadTrozos; i++)
        {
            GameObject trozo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trozo.transform.SetParent(raiz.transform, false);
            trozo.transform.localPosition = new Vector3(Random.Range(-medio + 0.3f, medio - 0.3f), Random.Range(0.2f, 1.3f), Random.Range(-0.5f, 0.5f));
            trozo.transform.localRotation = Random.rotation;
            trozo.transform.localScale = new Vector3(Random.Range(0.4f, 1.0f), Random.Range(0.3f, 0.6f), Random.Range(0.4f, 0.9f));
            Destroy(trozo.GetComponent<Collider>());
            ObjetoLanzable.Pintar(trozo, gris * Random.Range(0.85f, 1.1f));
        }

        // Viga caída
        GameObject viga = GameObject.CreatePrimitive(PrimitiveType.Cube);
        viga.transform.SetParent(raiz.transform, false);
        viga.transform.localPosition = new Vector3(0f, 1.1f, 0f);
        viga.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-18f, 18f));
        viga.transform.localScale = new Vector3(ancho, 0.35f, 0.35f);
        Destroy(viga.GetComponent<Collider>());
        ObjetoLanzable.Pintar(viga, new Color(0.45f, 0.43f, 0.40f));

        BoxCollider box = raiz.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, Mathf.Min(1.2f, alturaTecho * 0.5f), 0f);
        box.size = new Vector3(ancho, Mathf.Min(2.4f, alturaTecho), 1.2f);

        NavMeshObstacle obs = raiz.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box.center;
        obs.size = box.size;
        obs.carving = true;
        obs.carveOnlyStationary = false;

        ObstaculoDestructible destructible = raiz.AddComponent<ObstaculoDestructible>();
        destructible.ConfigurarDestructible("derrumbe de escombros", 240f, gris, new Vector3(0.35f, 0.25f, 0.3f), 18);

        // Escombros sueltos alrededor (sirven para lanzarlos contra el propio derrumbe o puertas)
        for (int i = 0; i < 4; i++)
        {
            // Del lado del jugador (forward apunta hacia él).
            Vector3 p = suelo + raiz.transform.forward * 1.5f + raiz.transform.right * Random.Range(-medio * 0.7f, medio * 0.7f) + Vector3.up * 0.5f;
            ObjetoLanzable.CrearPrimitivo("bloque de concreto", PrimitiveType.Cube, p,
                new Vector3(0.35f, 0.25f, 0.3f), gris, 7f);
        }

        GenerarPolvo(suelo + Vector3.up * 1.5f, 30);
        Sacudir(suelo, 7f, 1.2f);

        if (avisar)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                "¡DERRUMBE! El pasillo quedó bloqueado. Busca otra ruta o despeja los escombros con el tubo o lanzándoles objetos.",
                TipoIndicacion.PeligroCritico,
                6f);
        }
        return raiz;
    }

    // ───────────────────────────── Utilidades ─────────────────────────────

    /// <summary>
    /// Busca un punto del piso del jugador a cierta distancia, con línea de visión (misma sala/pasillo) y techo encima.
    /// </summary>
    bool BuscarPuntoCercaJugador(float distMin, float distMax, out Vector3 suelo, out float alturaTecho)
    {
        suelo = Vector3.zero;
        alturaTecho = 3f;
        Vector3 ojo = jugador.position + Vector3.up * 1.2f;

        for (int i = 0; i < 16; i++)
        {
            Vector2 dir2 = Random.insideUnitCircle.normalized;
            Vector3 dir = new Vector3(dir2.x, 0f, dir2.y);
            float dist = Random.Range(distMin, distMax);

            // Que no haya pared entre el jugador y el punto (misma sala/pasillo).
            if (Physics.SphereCast(ojo, 0.3f, dir, out _, dist + 0.8f, ~0, QueryTriggerInteraction.Ignore))
            {
                continue;
            }

            Vector3 p = ojo + dir * dist;
            if (!Physics.Raycast(p, Vector3.down, out RaycastHit abajo, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (!Physics.Raycast(p, Vector3.up, out RaycastHit arriba, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (abajo.normal.y < 0.9f) continue;

            suelo = abajo.point;
            alturaTecho = arriba.point.y - abajo.point.y;
            return alturaTecho > 1.8f;
        }
        return false;
    }

    void Sacudir(Vector3 origen, float intensidad, float duracion)
    {
        if (controladorJugador == null || jugador == null) return;
        float d = Vector3.Distance(origen, jugador.position);
        float factor = Mathf.Clamp01(1f - d / 20f);
        if (factor > 0.05f)
        {
            controladorJugador.AplicarSacudida(intensidad * factor, duracion);
        }
    }

    void GenerarChispas(Vector3 pos, int cantidad)
    {
        for (int i = 0; i < cantidad; i++)
        {
            GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = "Chispa";
            Destroy(c.GetComponent<Collider>());
            c.transform.position = pos + Random.insideUnitSphere * 0.1f;
            c.transform.localScale = Vector3.one * 0.03f;
            ObjetoLanzable.Pintar(c, new Color(1f, 0.85f, 0.3f));
            StartCoroutine(MoverParticula(c.transform, Random.insideUnitSphere * 3f + Vector3.down, 0.6f));
        }
        StartCoroutine(Destello(pos, new Color(1f, 0.8f, 0.4f), 4f, 0.15f));
    }

    void GenerarPolvo(Vector3 pos, int cantidad)
    {
        for (int i = 0; i < cantidad; i++)
        {
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            p.name = "Polvo";
            Destroy(p.GetComponent<Collider>());
            p.transform.position = pos + Random.insideUnitSphere * 0.8f;
            p.transform.localScale = Vector3.one * Random.Range(0.15f, 0.35f);
            ObjetoLanzable.Pintar(p, new Color(0.7f, 0.68f, 0.64f));
            StartCoroutine(MoverParticula(p.transform, Random.insideUnitSphere * 0.8f + Vector3.down * 0.6f, 1.6f, creciendo: true));
        }
    }

    IEnumerator MoverParticula(Transform t, Vector3 velocidad, float vida, bool creciendo = false)
    {
        float tiempo = 0f;
        Vector3 escalaInicial = t.localScale;
        while (tiempo < vida && t != null)
        {
            tiempo += Time.deltaTime;
            velocidad += Physics.gravity * (creciendo ? 0.02f : 0.5f) * Time.deltaTime;
            t.position += velocidad * Time.deltaTime;
            float k = tiempo / vida;
            t.localScale = creciendo ? escalaInicial * (1f + k * 2f) : escalaInicial * (1f - k);
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
    }

    IEnumerator Destello(Vector3 pos, Color color, float intensidad, float duracion)
    {
        GameObject go = new GameObject("Destello");
        go.transform.position = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = 6f;
        l.intensity = intensidad;
        float t = 0f;
        while (t < duracion)
        {
            t += Time.deltaTime;
            l.intensity = intensidad * (1f - t / duracion) * Random.Range(0.6f, 1.2f);
            yield return null;
        }
        Destroy(go);
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
