using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Modo historia del simulacro (catástrofe en la FICCT):
///
///  1. INTRO     Pantalla negra con la historia mientras se construye el NavMesh del edificio.
///  2. LLEGADA   Llegas tarde al segundo parcial. Debes subir al Aula Norte 2 del 4.º piso.
///               El edificio funciona normal: 27 personas caminan por pasillos y aulas.
///  3. EN EL AULA  El docente dicta la clase. En el 3.er piso, el tablero del laboratorio chisporrotea…
///  4. INCENDIO  Cortocircuito: se va la luz del 3.er piso y se prenden las cajas de cartón junto al tablero.
///               Nadie lo nota: el fuego crece solo (madera, papel, sillas). La alarma NO suena hasta que un
///               detector de humo lo detecta (o alguien pulsa un pulsador, que ahora sí funciona).
///  5. CATÁSTROFE  Revientan las baterías del laboratorio, cae el cielo raso, se corta la luz en todo el edificio.
///  5. ESCAPE    El fuego y el humo se propagan piso por piso. La escalera principal se derrumba,
///               luego el vestíbulo arde. Hay que rescatar heridos y llegar al patio antes del colapso.
///
/// Lo crea automáticamente <see cref="ArranqueEscenarioFICCT"/>: no hay que configurar nada en la escena.
/// </summary>
public class DirectorHistoriaFICCT : MonoBehaviour
{
    enum Fase { Intro, Llegada, EnAula, Incendio, Catastrofe, Escape }

    [Header("Tiempos")]
    [SerializeField] float minutosHastaColapso = 5f;
    [Tooltip("Segundos desde que el jugador entra al aula hasta que ocurre la tragedia.")]
    [SerializeField] float segundosEnAulaAntesDeTragedia = 45f;
    [Tooltip("Si el jugador tarda demasiado en llegar al aula, la catástrofe ocurre igual (segundos).")]
    [SerializeField] float segundosMaximosAntesDeCatastrofe = 600f;

    // La hora de llegada es la hora al azar de la partida; el examen empieza en la siguiente media hora.
    static float HoraExamen => Mathf.Ceil((HoraDelDia.Hora + 0.15f) * 2f) / 2f;
    static string Reloj(float h) { h = (h % 24f + 24f) % 24f; return $"{Mathf.FloorToInt(h):00}:{Mathf.FloorToInt(h % 1f * 60f):00}"; }
    static string[] lineasIntroCache;
    static string[] lineasIntro => lineasIntroCache ??= new[]
    {
        "FICCT — Facultad de Ingeniería en Ciencias de la Computación y Telecomunicaciones",
        $"Jueves 12 de diciembre · {Reloj(HoraDelDia.Hora)}",
        "",
        "Llegas tarde al segundo parcial de Sistemas Operativos.",
        $"El examen es a las {Reloj(HoraExamen)} en el Aula Norte 2, en el 4.º piso.",
        "",
        "Nadie sabe que, en el laboratorio de cómputo del 3.er piso,",
        "un tablero eléctrico lleva semanas recalentándose…",
    };

    // ── Estado ──
    Fase fase = Fase.Intro;
    static DirectorHistoriaFICCT actual;

    /// <summary>True mientras se muestra la pantalla de introducción (el HUD se oculta).</summary>
    public static bool EnIntro => actual != null && actual.fase == Fase.Intro;
    GameObject edificio;
    ControladorPrimeraPersona controlador;
    Transform jugador;
    SaludJugador saludJugador;
    EventosDinamicosEmergencia eventos;
    Transform puntoEncuentro;
    Transform[] salidas;
    MisionSalvarPersonas misionSalvar;

    AsyncOperation operacionNavMesh;
    bool navMeshListo;
    NavMeshSurface superficieNavMesh;
    bool navMeshPendiente;
    bool introTerminada;
    int lineasVisibles;
    int caracteresLineaActual;

    string subtitulo;
    float subtituloHasta;
    float alphaFlash;
    float alphaNegro = 1f;

    Vector3 objetivo;
    bool hayObjetivo;
    Vector3 siguienteEsquina;
    float proximoCalculoRuta;
    NavMeshPath ruta;

    int ultimoPisoJugador = -1;
    bool avisoOlorMostrado;
    float tiempoInicioLlegada;

    AudioSource fuenteFx;
    AudioSource fuenteSirena;
    AudioSource fuenteTablero;
    Vector3 posTablero;
    Vector3 origenIncendio;
    bool alarmaSonando;
    float proximaChispa;
    GUIStyle estiloIntro, estiloTitulo, estiloPanel, estiloSub, estiloMarcador, estiloPequeno;
    Texture2D texturaFondo;

    // ─────────────────────────────── Arranque ───────────────────────────────

    public void Inicializar(GameObject raizEdificio)
    {
        actual = this;
        edificio = raizEdificio;
    }

    void OnEnable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal += AlIniciarEmergenciaExterna;
    }

    void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= AlIniciarEmergenciaExterna;
    }

    void Start()
    {
        controlador = FindAnyObjectByType<ControladorPrimeraPersona>();
        if (controlador == null || edificio == null || !CoordenadasFICCT.Listo)
        {
            Debug.LogError("DirectorHistoriaFICCT: falta el jugador, el edificio o las coordenadas. Se desactiva el modo historia.");
            enabled = false;
            return;
        }

        jugador = controlador.transform;
        saludJugador = controlador.GetComponent<SaludJugador>();
        eventos = edificio.GetComponent<EventosDinamicosEmergencia>();
        ruta = new NavMeshPath();

        fuenteFx = gameObject.AddComponent<AudioSource>();
        fuenteFx.playOnAwake = false;
        fuenteSirena = gameObject.AddComponent<AudioSource>();
        fuenteSirena.playOnAwake = false;
        fuenteSirena.loop = true;
        fuenteSirena.volume = 0.35f;

        // Durante la intro el jugador no se mueve.
        controlador.enabled = false;

        ReubicarFuegosDeLaEscena();
        PrepararTablero();
        CrearPuntoEncuentroYSalidas();
        CrearMisiones();

        StartCoroutine(ConstruirNavMesh());
        StartCoroutine(SecuenciaPrincipal());
    }

    // ─────────────────────────────── NavMesh ───────────────────────────────

    IEnumerator ConstruirNavMesh()
    {
        // Espera a que existan los MeshColliders del edificio.
        yield return new WaitForFixedUpdate();
        yield return null;

        // Quita el NavMesh horneado de la escena de clase (está a otra altura y confunde a los agentes).
        NavMesh.RemoveAllNavMeshData();

        GameObject go = new GameObject("NavMesh_FICCT_Runtime");
        NavMeshSurface superficie = go.AddComponent<NavMeshSurface>();
        superficie.collectObjects = CollectObjects.All;
        superficie.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        superficie.layerMask = ~((1 << jugador.gameObject.layer) | (1 << 2));
        superficie.navMeshData = new NavMeshData(superficie.agentTypeID);
        superficie.AddData();
        superficieNavMesh = superficie;

        operacionNavMesh = RecolectarNavMesh();

        while (!operacionNavMesh.isDone)
        {
            yield return null;
        }

        navMeshListo = true;
        EdificioDestructible.AlCambiarEstructura += SolicitarRefrescoNavMesh;
        Debug.Log("DirectorHistoriaFICCT: NavMesh del edificio construido.");
    }

    /// <summary>
    /// Recalcula el NavMesh (en segundo plano) con la geometría actual: paredes derribadas abren
    /// atajos y losas caídas dejan de ser caminables.
    /// </summary>
    AsyncOperation RecolectarNavMesh()
    {
        NavMeshSurface superficie = superficieNavMesh;

        // Puertas, vidrios, obstáculos destructibles, objetos con física y triggers NO forman parte del piso navegable.
        List<Collider> desactivados = new List<Collider>();
        foreach (Collider c in FindObjectsByType<Collider>())
        {
            if (!c.enabled) continue;
            string n = c.gameObject.name;
            bool excluir = c.isTrigger || c.attachedRigidbody != null || c is CharacterController ||
                           n.StartsWith("Puerta_") || n.StartsWith("Vidrio_") || n.StartsWith("Obstaculo_") ||
                           n.StartsWith("CieloRaso");
            if (excluir)
            {
                c.enabled = false;
                desactivados.Add(c);
            }
        }

        AsyncOperation op = superficie.UpdateNavMesh(superficie.navMeshData); // recolecta aquí (síncrono)

        foreach (Collider c in desactivados)
        {
            if (c != null) c.enabled = true;
        }
        return op;
    }

    void SolicitarRefrescoNavMesh()
    {
        navMeshPendiente = true;
    }

    void RevisarRefrescoNavMesh()
    {
        if (navMeshPendiente && navMeshListo && superficieNavMesh != null && (operacionNavMesh == null || operacionNavMesh.isDone))
        {
            navMeshPendiente = false;
            operacionNavMesh = RecolectarNavMesh();
        }
    }

    void OnDestroy()
    {
        EdificioDestructible.AlCambiarEstructura -= SolicitarRefrescoNavMesh;
    }

    // ─────────────────────────────── Secuencia ───────────────────────────────

    IEnumerator SecuenciaPrincipal()
    {
        // 1) INTRO con texto que se escribe solo
        for (lineasVisibles = 0; lineasVisibles < lineasIntro.Length; lineasVisibles++)
        {
            string linea = lineasIntro[lineasVisibles];
            for (caracteresLineaActual = 0; caracteresLineaActual <= linea.Length; caracteresLineaActual++)
            {
                yield return new WaitForSeconds(0.025f);
            }
            yield return new WaitForSeconds(linea.Length == 0 ? 0.25f : 0.5f);
        }
        introTerminada = true;

        while (!navMeshListo || !PulsoContinuar())
        {
            yield return null;
        }

        // 2) LLEGADA
        GenerarPersonas();
        PosicionarJugadorEnEntrada();
        controlador.enabled = true;
        fase = Fase.Llegada;
        tiempoInicioLlegada = Time.time;
        EstablecerObjetivo(CoordenadasFICCT.B(2f, 43f, CoordenadasFICCT.PisoP4 + 1f));

        StartCoroutine(Desvanecer());
        yield return Decir($"Tú: (Vaya, {Reloj(HoraDelDia.Hora + 0.05f)}… tengo que subir hasta el 4.º piso.)", 4f);
        yield return Decir("Usa las escaleras principales (al oeste) o las de emergencia (al este).", 4f);

        // Espera a que llegue al aula, a que alguien active la alarma antes, o a que pase demasiado tiempo.
        while (fase == Fase.Llegada)
        {
            if (JugadorEnAula())
            {
                break;
            }
            if (Time.time - tiempoInicioLlegada > segundosMaximosAntesDeCatastrofe)
            {
                break;
            }
            yield return null;
        }

        // 3) EN EL AULA
        if (fase == Fase.Llegada)
        {
            fase = Fase.EnAula;
            hayObjetivo = false;
            if (JugadorEnAula())
            {
                float tragediaEn = Time.time + segundosEnAulaAntesDeTragedia;
                yield return Decir("Docente: Llega justo. Siéntese, estamos repasando antes del examen.", 3f);
                if (fase != Fase.EnAula) yield break;
                yield return Decir("Docente: …entonces, cuando dos procesos esperan un recurso que tiene el otro, ¿qué tenemos?", 4f);
                if (fase != Fase.EnAula) yield break;
                yield return Decir("Compañero: ¿Interbloqueo, inge?", 2.5f);
                if (fase != Fase.EnAula) yield break;
                yield return Decir("Docente: Exacto. Deadlock. Y las cuatro condiciones de Coffman son…", 4f);
                if (fase != Fase.EnAula) yield break;
                while (fase == Fase.EnAula && Time.time < tragediaEn)
                {
                    yield return null;
                }
            }
            else
            {
                yield return Decir("Tú: (Ya voy tardísimo…)", 2f);
            }

            if (fase == Fase.EnAula)
            {
                yield return Incendio(false);
            }
        }
    }

    bool PulsoContinuar()
    {
        return Keyboard.current != null &&
               (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame);
    }

    bool JugadorEnAula()
    {
        if (CoordenadasFICCT.PisoDeAltura(jugador.position.y) != 4) return false;
        Vector3 centroAula = CoordenadasFICCT.B(2f, 43f, CoordenadasFICCT.PisoP4);
        return Plano(jugador.position - centroAula).magnitude < 7f;
    }

    IEnumerator Desvanecer()
    {
        while (alphaNegro > 0f)
        {
            alphaNegro -= Time.deltaTime * 0.8f;
            yield return null;
        }
        alphaNegro = 0f;
    }

    IEnumerator Decir(string texto, float segundos)
    {
        subtitulo = texto;
        subtituloHasta = Time.time + segundos;
        yield return new WaitForSeconds(segundos);
    }

    void DecirSinEsperar(string texto, float segundos)
    {
        subtitulo = texto;
        subtituloHasta = Time.time + segundos;
    }

    // Si alguien activa un pulsador antes de tiempo (o cualquier otro sistema inicia la emergencia),
    // la catástrofe ocurre en ese instante.
    void AlIniciarEmergenciaExterna()
    {
        if (fase == Fase.Llegada || fase == Fase.EnAula)
        {
            // Algo inició la emergencia antes de tiempo: el incendio empieza ya.
            StartCoroutine(Incendio(true));
        }
        else if (fase == Fase.Incendio)
        {
            StartCoroutine(SuenaLaAlarma());
        }
    }

    // ─────────────────────────────── Catástrofe ───────────────────────────────

    /// <summary>
    /// El accidente: un cortocircuito en el tablero del laboratorio prende las cajas de cartón de al lado.
    /// No suena ninguna alarma: el fuego crece solo hasta que un detector de humo lo detecta.
    /// </summary>
    IEnumerator Incendio(bool inmediato)
    {
        if (fase == Fase.Incendio || fase == Fase.Catastrofe || fase == Fase.Escape) yield break;
        fase = Fase.Incendio;
        hayObjetivo = false;

        // Cortocircuito: arco eléctrico, chispazo, parpadeo y se va la luz del 3.er piso.
        if (fuenteTablero != null)
        {
            fuenteTablero.Stop();
            fuenteTablero.PlayOneShot(SonidosSintetizados.Chispazo(), 1f);
        }
        for (int k = 0; k < 6; k++) CrearDestello(posTablero + Random.insideUnitSphere * 0.4f, new Color(0.6f, 0.75f, 1f), 9f, 6f, 0.15f);
        float finParpadeo = Time.time + 1.6f;
        while (Time.time < finParpadeo)
        {
            AmbientacionFICCT.EstadoLuz(3, Random.value > 0.5f, Random.Range(0.3f, 1f));
            yield return new WaitForSeconds(Random.Range(0.05f, 0.18f));
        }
        AmbientacionFICCT.CortarLuz(3);

        int prendidos = SistemaFuego.EncenderCerca(origenIncendio, 2.5f, 3);
        if (prendidos == 0)
        {
            // Sin nada combustible cerca (por si acaso): un foco pequeño apagable en el rincón del tablero.
            CrearFuego(origenIncendio, false, 0.9f);
        }
        Debug.Log($"FICCT: cortocircuito en el tablero del laboratorio ({prendidos} objetos encendidos).");

        if (JugadorEnPiso(4))
        {
            yield return Esperar(1f);
            yield return Decir("Compañera: ¿Escucharon eso? Abajo se fue la luz…", 2.5f);
            yield return Decir("Docente: Otra vez el laboratorio. Ya vendrá mantenimiento. Sigamos.", 2.5f);
        }
        else if (JugadorEnPiso(3))
        {
            yield return Decir("Tú: (¡¿Qué fue ese chispazo?! …se fue la luz en todo el piso.)", 2.5f);
        }

        // El fuego crece por su cuenta; si a los 15 s ningún detector lo vio, alguien abajo pulsa la alarma.
        float limite = Time.time + (inmediato ? 2f : 15f);
        while (!alarmaSonando && Time.time < limite) yield return null;
        if (!alarmaSonando && GestorEmergencia.Instancia != null && !GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            Aviso("Alguien activó un pulsador de alarma en el 3.er piso.", TipoIndicacion.Advertencia);
            GestorEmergencia.Instancia.IniciarEmergencia();
        }
        if (!alarmaSonando) yield return SuenaLaAlarma();
    }

    bool JugadorEnPiso(int piso) => CoordenadasFICCT.PisoDeAltura(jugador.position.y) == piso;

    /// <summary>Recién ahora suena la alarma: la gente se levanta y empieza la evacuación.</summary>
    IEnumerator SuenaLaAlarma()
    {
        if (alarmaSonando) yield break;
        alarmaSonando = true;
        if (GestorEmergencia.Instancia != null && !GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            GestorEmergencia.Instancia.IniciarEmergencia();
        }
        AudioClip clipAlarma = Resources.Load<AudioClip>("Sonidos/AlarmaIncendio");
        fuenteSirena.clip = clipAlarma != null ? clipAlarma : SonidosSintetizados.Sirena();
        fuenteSirena.Play();
        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.ConfigurarTiempoLimite(minutosHastaColapso * 60f);
        }

        fase = Fase.Catastrofe;
        Aviso("¡ALARMA DE INCENDIO! Fuego en el laboratorio de cómputo del 3.er piso.", TipoIndicacion.PeligroCritico);
        yield return Decir("Docente: ¡Eso es la alarma! Dejen todo, ¡salgan en orden por las escaleras!", 2.5f);
        yield return Decir("Docente: ¡No usen el ascensor! ¡Si hay humo, agáchense!", 2f);
        yield return Decir("Compañera: No… no puedo moverme… (está en shock: guíala con [E])", 2.5f);

        fase = Fase.Escape;
        EstablecerObjetivo(puntoEncuentro.position);
        StartCoroutine(PropagacionDelDesastre());
    }

    /// <summary>Las baterías de respaldo del laboratorio revientan con el calor.</summary>
    void ExplosionBaterias()
    {
        Vector3 centroLab = CoordenadasFICCT.B(-16f, -6f, CoordenadasFICCT.PisoP3 + 1f);
        fuenteFx.PlayOneShot(SonidosSintetizados.Explosion(), 1f);
        alphaFlash = JugadorEnPiso(3) ? 1f : 0.45f;
        controlador.AplicarSacudida(JugadorEnPiso(3) ? 11f : 6f, 1.8f);
        CrearDestello(centroLab, new Color(1f, 0.6f, 0.25f), 60f, 40f, 1.2f);
        EdificioDestructible.Explosion(centroLab, 9f, 850f, gameObject);
        SistemaFuego.OndaDeCalor(centroLab, 9f, 600f);
        AmbientacionFICCT.CortarLuz(0);
        SoltarHumo(-16f, -6f, CoordenadasFICCT.PisoP3, 7f, 0.9f);   // la explosión llena el laboratorio de humo
        // Cables pelados que quedaron colgando del laboratorio: electrocutan a quien pase muy cerca.
        CableSuelto.Crear(CoordenadasFICCT.B(-13.5f, -3.5f, CoordenadasFICCT.PisoP3 + 0.4f));
        CableSuelto.Crear(CoordenadasFICCT.B(-19f, -9f, CoordenadasFICCT.PisoP3 + 0.4f));
        // La onda vuelca casilleros que quedan tapando algunas puertas.
        int casilleros = CasillerosBloqueo.Colocar(Random.Range(4, 7), jugador.position);
        Debug.Log($"DirectorHistoriaFICCT: {casilleros} casilleros tapan puertas.");
        RomperVentanasCerca(centroLab, 22f);
        if (Vector3.Distance(jugador.position, centroLab) < 30f) RomperVentanasCerca(jugador.position, 9f);
        if (eventos != null)
        {
            eventos.ForzarDesprendimientoCerca();
            eventos.ForzarCaidaLuminaria();
        }
    }

    IEnumerator PropagacionDelDesastre()
    {
        float p2 = CoordenadasFICCT.PisoP2, p3 = CoordenadasFICCT.PisoP3, p4 = CoordenadasFICCT.PisoP4, p1 = CoordenadasFICCT.PisoP1;

        yield return Esperar(20f);
        ExplosionBaterias();
        Aviso("¡EXPLOSIÓN en el laboratorio del 3.er piso! Se cortó la luz en todo el edificio.", TipoIndicacion.PeligroCritico);
        fuenteFx.PlayOneShot(SonidosSintetizados.Crujido(), 0.8f);

        yield return Esperar(25f);
        // El fuego sube por el ducto de cables al 4.º piso (Lab de Redes, encima del laboratorio).
        if (SistemaFuego.EncenderCerca(CoordenadasFICCT.B(-16f, 0f, p4 + 0.5f), 6f, 3) == 0)
            CrearFuego(CoordenadasFICCT.B(-16f, 0f, p4), false, 1.4f);
        CrearFuego(CoordenadasFICCT.B(-16f, 0f, p4), true, 2.2f);
        SoltarHumo(-16f, 0f, p4, 5f, 0.6f);
        Aviso("El fuego subió al 4.º piso. ¡El humo baja por los pasillos: agáchate [Ctrl/C]!", TipoIndicacion.PeligroCritico);
        fuenteFx.PlayOneShot(SonidosSintetizados.Crujido(), 0.7f);

        yield return Esperar(20f);
        // Derrumbe en la escalera principal, en el descanso entre el 3.er y el 2.º piso
        Vector3 descanso = CoordenadasFICCT.B(-23.5f, -36f, (p2 + p3) * 0.5f);
        if (eventos != null)
        {
            Quaternion rot = Quaternion.LookRotation(CoordenadasFICCT.Direccion(0f, 1f, 0f), Vector3.up);
            eventos.CrearDerrumbeBloqueante(descanso, 3f, rot, 7f, false);
        }
        fuenteFx.PlayOneShot(SonidosSintetizados.Explosion(2.5f), 0.7f);
        controlador.AplicarSacudida(6f, 1.4f);
        EdificioDestructible.Explosion(descanso + Vector3.up * 3f, 6f, 520f, gameObject);
        MarcarSenales("Escalera_Principal", EstadoSenalSalida.SalidaBloqueada);
        Aviso("¡DERRUMBE en la ESCALERA PRINCIPAL (entre el 3.er y 2.º piso)! Usa la escalera de EMERGENCIA (lado este) o despeja los escombros.", TipoIndicacion.PeligroCritico);

        yield return Esperar(25f);
        // Cortocircuito en el tablero del 2.º piso por la sobrecarga.
        Vector3 tablero2 = CoordenadasFICCT.B(-5f, -19.4f, p2 + 1.2f);
        for (int k = 0; k < 4; k++) CrearDestello(tablero2 + Random.insideUnitSphere * 0.4f, new Color(0.6f, 0.75f, 1f), 8f, 6f, 0.15f);
        if (SistemaFuego.EncenderCerca(tablero2, 4f, 2) == 0) CrearFuego(CoordenadasFICCT.B(-5.5f, -18f, p2), false, 1.1f);
        CableSuelto.Crear(tablero2 + CoordenadasFICCT.Direccion(0.6f, 0.6f, 0f) * 0.8f);
        CrearFuego(CoordenadasFICCT.B(-12f, -5f, p2), true, 2f);
        SoltarHumo(-8f, -12f, p2, 4f, 0.5f);
        Aviso("El fuego se propaga al 2.º piso.", TipoIndicacion.Advertencia);

        // Las escaleras dañadas por el calor ceden: siempre queda un camino, pero hay que encontrarlo.
        yield return Esperar(10f);
        bool principalArriba = Random.value < 0.5f;
        Vector3 hueco1 = principalArriba ? ColapsoEscalera.Principal(4) : ColapsoEscalera.Emergencia(4);
        fuenteFx.PlayOneShot(SonidosSintetizados.Explosion(2f), 0.6f);
        controlador.AplicarSacudida(5f, 1.2f);
        Aviso(principalArriba
            ? "¡Se DESPLOMÓ el tramo de la escalera PRINCIPAL entre el 4.º y el 3.er piso! Desde el 4.º baja por la de EMERGENCIA."
            : "¡Se DESPLOMÓ el tramo de la escalera de EMERGENCIA entre el 4.º y el 3.er piso! Desde el 4.º baja por la PRINCIPAL.",
            TipoIndicacion.PeligroCritico);
        yield return Esperar(22f);
        Vector3 hueco2 = ColapsoEscalera.Emergencia(2);
        fuenteFx.PlayOneShot(SonidosSintetizados.Explosion(2f), 0.6f);
        controlador.AplicarSacudida(5f, 1.2f);
        Aviso("¡Cayó la escalera de EMERGENCIA entre el 2.º y el 1.er piso! En el 2.º cruza el pasillo hasta la escalera PRINCIPAL.",
            TipoIndicacion.PeligroCritico);

        yield return Esperar(40f);
        // El vestíbulo de la entrada principal arde: queda la salida de emergencia del este.
        CrearFuego(CoordenadasFICCT.B(8f, -45f, p1), true, 3.2f);
        CrearFuego(CoordenadasFICCT.B(4f, -40f, p1), false, 1.3f);
        MarcarSenales("Salida_Principal", EstadoSenalSalida.SalidaBloqueada);
        Aviso("¡El vestíbulo de la ENTRADA PRINCIPAL está en llamas! Sal por la salida de EMERGENCIA (este).", TipoIndicacion.PeligroCritico);

        while (GestorSimulacro.Instancia != null && !GestorSimulacro.Instancia.SimulacroFinalizado)
        {
            yield return Esperar(18f);
            fuenteFx.PlayOneShot(SonidosSintetizados.Crujido(), 0.8f);
            controlador.AplicarSacudida(2.5f, 1f);

            // Réplica: la estructura debilitada por el fuego cede y se desprenden techos y muros.
            List<Fuego> activos = new List<Fuego>();
            foreach (Fuego f in FindObjectsByType<Fuego>())
            {
                if (f != null && f.Encendido) activos.Add(f);
            }
            if (activos.Count > 0)
            {
                Fuego elegido = activos[Random.Range(0, activos.Count)];
                Vector3 p = elegido.transform.position + Vector3.up * 4f + Random.insideUnitSphere * 3f;
                EdificioDestructible.Explosion(p, 4.5f, 320f, gameObject);
                CieloRaso.Derribar(elegido.transform.position + Vector3.up * 3f, 3f);
            }
        }
    }

    IEnumerator Esperar(float segundos)
    {
        float fin = Time.time + segundos;
        while (Time.time < fin)
        {
            if (GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.SimulacroFinalizado)
            {
                fuenteSirena.Stop();
                yield break;
            }
            yield return null;
        }
    }

    void Aviso(string texto, TipoIndicacion tipo)
    {
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(texto, tipo, 6f);
    }

    // ─────────────────────────────── Construcción del escenario ───────────────────────────────

    void PosicionarJugadorEnEntrada()
    {
        // En el patio, frente a la rampa de la entrada principal (suelo del patio, Z = 0 en Blender).
        Vector3 deseado = CoordenadasFICCT.B(8f, -62f, 0f);
        Vector3 suelo = deseado;
        string origenSuelo = "coordenadas";

        // 1) Lo más confiable: el NavMesh ya construido marca exactamente dónde se puede caminar.
        if (NavMesh.SamplePosition(deseado, out NavMeshHit navHit, 4f, NavMesh.AllAreas))
        {
            suelo = navHit.position;
            origenSuelo = "NavMesh";
        }

        // 2) Ajuste fino con un rayo corto hacia abajo (el NavMesh puede quedar unos cm arriba).
        if (Physics.Raycast(suelo + Vector3.up * 1.0f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            suelo = hit.point;
            origenSuelo += " + rayo (" + hit.collider.name + ")";
        }

        CharacterController cc = controlador.GetComponent<CharacterController>();
        float offset = cc != null ? cc.height * 0.5f - cc.center.y + cc.skinWidth + 0.02f : 1f;
        Vector3 pos = suelo + Vector3.up * offset;
        controlador.Teletransportar(pos);

        Vector3 mirar = Plano(CoordenadasFICCT.B(8f, -40f, CoordenadasFICCT.PisoP1) - pos);
        if (mirar.sqrMagnitude > 0.01f)
        {
            jugador.rotation = Quaternion.LookRotation(mirar.normalized, Vector3.up);
        }

        LimiteEscenario limite = controlador.GetComponent<LimiteEscenario>();
        if (limite != null) limite.EstablecerPuntoInicio(pos);

        Debug.Log($"[Historia] Jugador ubicado en {pos} (suelo {suelo.y:F2} por {origenSuelo}). " +
                  $"Piso P1 en Unity Y={CoordenadasFICCT.AlturaUnityPiso(CoordenadasFICCT.PisoP1):F2}, patio Y={CoordenadasFICCT.B(8f, -62f, 0f).y:F2}");
        StartCoroutine(DiagnosticoInicio());
    }

    /// <summary>Durante los primeros segundos registra si el jugador está en el suelo (para depurar).</summary>
    IEnumerator DiagnosticoInicio()
    {
        CharacterController cc = controlador.GetComponent<CharacterController>();
        for (int i = 0; i < 4; i++)
        {
            yield return new WaitForSeconds(0.75f);
            bool hayDebajo = Physics.Raycast(jugador.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit h, 50f, ~0, QueryTriggerInteraction.Ignore);
            Debug.Log($"[Historia] t+{(i + 1) * 0.75f:F2}s  pos={jugador.position}  enSuelo={(cc != null && cc.isGrounded)}  " +
                      $"controlador={(controlador.enabled ? "ON" : "OFF")}  debajo={(hayDebajo ? h.collider.name + " a " + h.distance.ToString("F2") + " m" : "NADA")}");
        }
    }

    void CrearPuntoEncuentroYSalidas()
    {
        Vector3 centro = CoordenadasFICCT.B(14f, -76f, 0f);
        Transform visual = CoordenadasFICCT.BuscarHijo(edificio.transform, "Zona_Punto_Encuentro_Visual");
        if (visual != null)
        {
            Renderer r = visual.GetComponent<Renderer>();
            if (r != null) centro = r.bounds.center;
        }

        ZonaPuntoEncuentro existente = FindAnyObjectByType<ZonaPuntoEncuentro>();
        if (existente != null)
        {
            puntoEncuentro = existente.transform;
        }
        else
        {
            GameObject go = new GameObject("PuntoEncuentro_Patio");
            go.transform.position = centro;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = CoordenadasFICCT.Tamano(16f, 16f, 4f);
            box.center = Vector3.up * 1.5f;
            go.AddComponent<ZonaPuntoEncuentro>();
            puntoEncuentro = go.transform;
        }

        salidas = new[]
        {
            CrearMarcador("Salida_Principal_Sur", CoordenadasFICCT.B(8f, -53f, CoordenadasFICCT.PisoP1)),
            CrearMarcador("Salida_Emergencia_Este", CoordenadasFICCT.B(31f, 15.3f, CoordenadasFICCT.PisoP1)),
        };
    }

    Transform CrearMarcador(string nombre, Vector3 pos)
    {
        GameObject go = new GameObject(nombre);
        go.transform.position = pos;
        return go.transform;
    }

    void CrearMisiones()
    {
        GameObject go = new GameObject("Misiones_Historia");

        if (FindAnyObjectByType<MisionSalvarPersonas>() == null)
        {
            misionSalvar = go.AddComponent<MisionSalvarPersonas>();
            misionSalvar.ConfigurarTextos("Rescatar personas",
                "Encuentra a los heridos y a las personas en shock y guíalas con [E] hasta el patio.", true);
        }
        if (FindAnyObjectByType<MisionPulsadorAlarma>() == null)
        {
            go.AddComponent<MisionPulsadorAlarma>().ConfigurarTextos("Activar un pulsador de alarma",
                "La alarma automática falló en varios pisos: activa un pulsador manual rojo [E].", false);
        }
        if (FindAnyObjectByType<MisionCerrarPuertasHumo>() == null)
        {
            go.AddComponent<MisionCerrarPuertasHumo>().ConfigurarTextos("Cerrar una puerta contra el humo",
                "Cierra con [E] una puerta abierta para frenar el humo.", false);
        }
        if (FindAnyObjectByType<MisionSalvarDecano>() == null)
        {
            go.AddComponent<MisionSalvarDecano>().ConfigurarTextos("Rescatar al Decano",
                "Ve a la Oficina del Decano en Planta Baja, rescátalo [E] y llévalo al patio (+100 pts).", false);
        }
    }

    /// <summary>Los dos fuegos que traía la escena de clase se mueven al laboratorio del 3.er piso.</summary>
    void ReubicarFuegosDeLaEscena()
    {
        Fuego[] fuegos = FindObjectsByType<Fuego>();
        Vector3[] destinos =
        {
            CoordenadasFICCT.B(-22f, -8f, CoordenadasFICCT.PisoP3),
            CoordenadasFICCT.B(-12f, 6f, CoordenadasFICCT.PisoP3),
        };
        for (int i = 0; i < fuegos.Length; i++)
        {
            fuegos[i].transform.position = destinos[i % destinos.Length] + Vector3.right * (i / destinos.Length);
        }
    }

    // ─────────────────────────────── Personas ───────────────────────────────

    /// <summary>El tablero eléctrico del laboratorio (3.er piso): zumba y chisporrotea antes del accidente.</summary>
    void PrepararTablero()
    {
        Transform panel = CoordenadasFICCT.BuscarHijo(edificio.transform, "Panel_Electrico_P3_01");
        posTablero = panel != null ? panel.position : CoordenadasFICCT.B(-5f, -19.4f, 24f);
        origenIncendio = posTablero;
        if (AmbientacionFICCT.Datos != null && AmbientacionFICCT.Datos.origenes != null && AmbientacionFICCT.Datos.origenes.Length > 0)
        {
            origenIncendio = AmbientacionFICCT.P(AmbientacionFICCT.Datos.origenes[0].p);
        }
        GameObject go = new GameObject("Sonido_Tablero_Lab");
        go.transform.position = posTablero;
        fuenteTablero = go.AddComponent<AudioSource>();
        fuenteTablero.clip = SonidosSintetizados.Zumbido();
        fuenteTablero.loop = true;
        fuenteTablero.spatialBlend = 1f;
        fuenteTablero.volume = 0.35f;
        fuenteTablero.minDistance = 1.5f;
        fuenteTablero.maxDistance = 14f;
        fuenteTablero.rolloffMode = AudioRolloffMode.Linear;
        fuenteTablero.Play();
        proximaChispa = Time.time + 5f;
    }

    GameObject ultimoCreado;

    /// <summary>Agrega una actividad (clase, caminar, charla, banca) al último NPC creado.</summary>
    ActividadNPC Actividad(TipoActividad tipo, AulaAmb aula = null)
    {
        if (ultimoCreado == null) return null;
        ActividadNPC a = ultimoCreado.AddComponent<ActividadNPC>();
        a.Tipo = tipo;
        a.Aula = aula;
        return a;
    }

    Vector2 PuntoEnAula(AulaAmb a, float margen = 1.2f) =>
        new Vector2(Random.Range(a.min[0] + margen, a.max[0] - margen), Random.Range(a.min[1] + margen, a.max[1] - margen));

    void GenerarPersonas()
    {
        GameObject prefab = Resources.Load<GameObject>("FICCT/Persona");
        if (prefab == null)
        {
            Debug.LogError("DirectorHistoriaFICCT: falta Assets/Resources/FICCT/Persona.prefab");
            return;
        }

        Transform contenedor = new GameObject("Personas_FICCT").transform;
        float p2 = CoordenadasFICCT.PisoP2, p3 = CoordenadasFICCT.PisoP3, p4 = CoordenadasFICCT.PisoP4;
        int creadas = 0;
        ActividadNPC.Reiniciar();
        DatosAmbientacion datos = AmbientacionFICCT.Datos;

        // Tu curso: Aula Norte 2 (Aula 412, 4.º piso)
        AulaAmb miAula = AmbientacionFICCT.AulaPorNombre("Aula 412");
        if (miAula != null)
        {
            float z = AmbientacionFICCT.PisoZ(miAula.piso);
            creadas += Crear<NPCEvacuador>(prefab, contenedor, "Docente", miAula.pizarra[0] - miAula.frente[0] * 1.6f, miAula.pizarra[1] - miAula.frente[1] * 1.6f, z, new Color(0.15f, 0.18f, 0.25f), 1.2f);
            Actividad(TipoActividad.DocenteEnClase, miAula);
            for (int i = 0; i < 10; i++)
            {
                Vector2 q = PuntoEnAula(miAula);
                creadas += Crear<NPCEvacuador>(prefab, contenedor, $"Companero_{i + 1}", q.x, q.y, z, ColorAlumno(), 1.5f);
                Actividad(TipoActividad.AlumnoEnClase, miAula);
            }
            Vector2 c = PuntoEnAula(miAula);
            creadas += Crear<NPCDesorientado>(prefab, contenedor, "Companera_EnShock", c.x, c.y, z, new Color(0.95f, 0.78f, 0.18f), 1f);
            Actividad(TipoActividad.AlumnoEnClase, miAula);
        }
        else
        {
            creadas += Crear<NPCEvacuador>(prefab, contenedor, "Docente", 2f, 47.5f, p4, new Color(0.15f, 0.18f, 0.25f), 1.2f);
            creadas += Crear<NPCDesorientado>(prefab, contenedor, "Companera_EnShock", 5f, 44.5f, p4, new Color(0.95f, 0.78f, 0.18f), 1f);
        }

        if (datos != null)
        {
            // Las demás aulas con clase: un docente dictando y alumnos sentados.
            int nAula = 0;
            foreach (AulaAmb a in datos.aulas)
            {
                if (!a.clase || a == miAula) continue;
                float z = AmbientacionFICCT.PisoZ(a.piso);
                bool grande = a.nombre.Contains("Auditorio");
                if (a.docente)
                {
                    creadas += Crear<NPCEvacuador>(prefab, contenedor, $"Docente_{a.nombre}", a.pizarra[0] - a.frente[0] * 1.6f, a.pizarra[1] - a.frente[1] * 1.6f, z, new Color(0.15f, 0.18f, 0.25f), 1.2f);
                    Actividad(TipoActividad.DocenteEnClase, a);
                }
                int alumnos = grande ? 8 : (a.lab ? 4 : 3 + (nAula % 2));
                for (int i = 0; i < alumnos; i++)
                {
                    Vector2 q = PuntoEnAula(a);
                    creadas += Crear<NPCEvacuador>(prefab, contenedor, $"Alumno_{a.nombre}_{i + 1}", q.x, q.y, z, ColorAlumno(), 1.5f);
                    Actividad(TipoActividad.AlumnoEnClase, a);
                }
                nAula++;
            }

            // Pasillos: gente que camina, grupos que charlan y gente sentada en bancas y mesas.
            List<PuntoAmb> interes = new List<PuntoAmb>(), charla = new List<PuntoAmb>(), banca = new List<PuntoAmb>(), mesa = new List<PuntoAmb>();
            foreach (PuntoAmb pt in datos.puntos)
            {
                Vector3 w = AmbientacionFICCT.P(pt.p);
                switch (pt.tipo)
                {
                    case "interes": interes.Add(pt); ActividadNPC.PuntosInteres.Add(w); break;
                    case "maquina": ActividadNPC.PuntosInteres.Add(w); break;
                    case "charla": charla.Add(pt); break;
                    case "banca": banca.Add(pt); ActividadNPC.PuntosInteres.Add(w); break;
                    case "mesa": mesa.Add(pt); break;
                }
            }

            for (int i = 0; i < 16 && interes.Count > 0; i++)
            {
                PuntoAmb pt = interes[Random.Range(0, interes.Count)];
                creadas += Crear<NPCEvacuador>(prefab, contenedor, $"Caminante_{i + 1}", pt.p[0] + Random.Range(-2f, 2f), pt.p[1] + Random.Range(-2f, 2f), pt.p[2], ColorAlumno(), 7f);
                Actividad(TipoActividad.Caminante);
            }

            Barajar(charla);
            for (int g = 0; g < Mathf.Min(5, charla.Count); g++)
            {
                PuntoAmb pt = charla[g];
                Vector3 centro = AmbientacionFICCT.P(pt.p);
                int n = Random.Range(2, 4);
                for (int k = 0; k < n; k++)
                {
                    float ang = k * Mathf.PI * 2f / n + Random.value * 0.4f;
                    float bx = pt.p[0] + Mathf.Cos(ang) * 0.75f, by = pt.p[1] + Mathf.Sin(ang) * 0.75f;
                    creadas += Crear<NPCEvacuador>(prefab, contenedor, $"Charla_{g + 1}_{k + 1}", bx, by, pt.p[2], ColorAlumno(), 3f);
                    ActividadNPC a = Actividad(TipoActividad.Charla);
                    if (a != null) { a.Punto = CoordenadasFICCT.B(bx, by, pt.p[2]); a.MirarHacia = centro; }
                }
            }

            Barajar(banca);
            for (int i = 0; i < Mathf.Min(5, banca.Count); i++)
            {
                PuntoAmb pt = banca[i];
                float bx = pt.p[0] - 0.25f;
                creadas += Crear<NPCEvacuador>(prefab, contenedor, $"EnBanca_{i + 1}", pt.p[0] + 0.6f, pt.p[1], pt.p[2], ColorAlumno(), 3f);
                ActividadNPC a = Actividad(TipoActividad.Sentado);
                if (a != null) { a.Punto = CoordenadasFICCT.B(bx, pt.p[1], pt.p[2]); a.MirarHacia = CoordenadasFICCT.B(bx + 2f, pt.p[1], pt.p[2]); a.Escribiendo = Random.value < 0.3f; }
            }

            Barajar(mesa);
            for (int i = 0; i < Mathf.Min(5, mesa.Count); i++)
            {
                PuntoAmb pt = mesa[i];
                int n = Random.Range(1, 3);
                for (int k = 0; k < n; k++)
                {
                    float ang = (45f + k * 180f) * Mathf.Deg2Rad;
                    float bx = pt.p[0] + Mathf.Cos(ang) * 0.85f, by = pt.p[1] + Mathf.Sin(ang) * 0.85f;
                    creadas += Crear<NPCEvacuador>(prefab, contenedor, $"EnMesa_{i + 1}_{k + 1}", pt.p[0] + Mathf.Cos(ang) * 1.6f, pt.p[1] + Mathf.Sin(ang) * 1.6f, pt.p[2], ColorAlumno(), 3f);
                    ActividadNPC a = Actividad(TipoActividad.Sentado);
                    if (a != null) { a.Punto = CoordenadasFICCT.B(bx, by, pt.p[2]); a.MirarHacia = CoordenadasFICCT.B(pt.p[0], pt.p[1], pt.p[2]); a.Escribiendo = true; }
                }
            }
        }

        // Persona desorientada en el 2.º piso
        creadas += Crear<NPCDesorientado>(prefab, contenedor, "Persona_Desorientada_P2", 5f, -20f, p2, new Color(0.95f, 0.78f, 0.18f), 2f);
        Actividad(TipoActividad.Caminante);

        // Decano de la FICCT — único en todo el edificio (+100 pts)
        if (FindAnyObjectByType<NPCDecano>() == null)
        {
            creadas += Crear<NPCDecano>(prefab, contenedor, "Decano_FICCT", 2.2f, 44.8f, CoordenadasFICCT.PisoP1, new Color(0.10f, 0.14f, 0.24f), 0.5f);
        }

        // 5 personas adicionales (Administrativo, Personal de Limpieza, Técnico de Laboratorio, Seguridad)
        creadas += Crear<NPCEvacuador>(prefab, contenedor, "Administrativo_Decanato_P1", 8.5f, 40.5f, CoordenadasFICCT.PisoP1, new Color(0.24f, 0.30f, 0.42f), 3.0f);
        Actividad(TipoActividad.Caminante);

        creadas += Crear<NPCEvacuador>(prefab, contenedor, "Limpieza_Vestibulo_P1", 6.5f, -22.0f, CoordenadasFICCT.PisoP1, new Color(0.18f, 0.52f, 0.62f), 6.0f);
        Actividad(TipoActividad.Caminante);

        creadas += Crear<NPCEvacuador>(prefab, contenedor, "Limpieza_Pasillo_P3", 6.0f, 10.0f, p3, new Color(0.18f, 0.52f, 0.62f), 6.0f);
        Actividad(TipoActividad.Caminante);

        creadas += Crear<NPCEvacuador>(prefab, contenedor, "TecnicoLab_Computo_P3", -12.0f, 5.0f, p3, new Color(0.86f, 0.88f, 0.92f), 3.5f);
        Actividad(TipoActividad.Caminante);

        creadas += Crear<NPCEvacuador>(prefab, contenedor, "Seguridad_Entrada_P1", 8.0f, -44.0f, CoordenadasFICCT.PisoP1, new Color(0.12f, 0.16f, 0.26f), 4.0f);
        Actividad(TipoActividad.Caminante);

        // Docente herido/atrapado en el 2.º piso (+50 pts)
        creadas += Crear<NPCAtrapadoHerido>(prefab, contenedor, "Docente_Herido_P2", 20.5f, -5.0f, p2, new Color(0.15f, 0.22f, 0.35f), 0.5f);

        // Heridos / atrapados (requieren al jugador, +30 pts)
        creadas += Crear<NPCAtrapadoHerido>(prefab, contenedor, "Herido_LabRedes_P4", -7.5f, 14.5f, p4, new Color(0.92f, 0.25f, 0.25f), 0.5f);
        creadas += Crear<NPCAtrapadoHerido>(prefab, contenedor, "Herido_AulaNorte1_P3", -18.6f, 43.5f, p3, new Color(0.92f, 0.25f, 0.25f), 0.5f);
        creadas += Crear<NPCAtrapadoHerido>(prefab, contenedor, "Herido_AulaOeste_P2", -14f, 20.5f, p2, new Color(0.92f, 0.25f, 0.25f), 0.5f);

        Debug.Log($"DirectorHistoriaFICCT: {creadas} personas generadas en los 4 pisos.");
    }

    static void Barajar<T>(List<T> l)
    {
        for (int i = l.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (l[i], l[j]) = (l[j], l[i]);
        }
    }

    int Crear<T>(GameObject prefab, Transform contenedor, string nombre, float bx, float by, float bz, Color color, float radioRutina)
        where T : NPCBase
    {
        ultimoCreado = null;
        Vector3 deseado = CoordenadasFICCT.B(bx, by, bz);
        if (!NavMesh.SamplePosition(deseado, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            Debug.LogWarning($"DirectorHistoriaFICCT: no hay NavMesh cerca de {nombre} ({deseado}).");
            return 0;
        }

        GameObject go = Instantiate(prefab, hit.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), contenedor);
        go.name = nombre;

        NPCBase npc = go.GetComponent<NPCBase>();
        if (!(npc is T))
        {
            Transform cuerpo = go.transform.childCount > 0 ? go.transform.GetChild(0) : null;
            if (npc != null) DestroyImmediate(npc);
            npc = go.AddComponent<T>();
            MotorMovimientoNavMesh motor = go.GetComponent<MotorMovimientoNavMesh>();
            if (motor != null && cuerpo != null) motor.InicializarCuerpoVisual(cuerpo, 0.12f, 3f);
        }

        // Rigidbody cinemático: necesario para que el humo y el fuego (triggers) detecten y dañen a la persona.
        Rigidbody rbNpc = go.GetComponent<Rigidbody>();
        if (rbNpc == null) rbNpc = go.AddComponent<Rigidbody>();
        rbNpc.isKinematic = true;
        rbNpc.useGravity = false;

        npc.ConfigurarRutina(radioRutina, new Vector2(2f, 6f));
        npc.AsignarConfiguracion(puntoEncuentro, null, salidas);

        Renderer rend = go.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            rend.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", color);
            mpb.SetColor("_Color", color);
            rend.SetPropertyBlock(mpb);
        }

        // Identidad (nombre, fecha de nacimiento), categoría de puntuación y figura humana.
        bool esDecano = npc is NPCDecano || nombre.StartsWith("Decano");
        bool esDocente = !esDecano && nombre.StartsWith("Docente");
        bool esSeguridad = !esDecano && nombre.StartsWith("Seguridad");
        bool esTecnico = !esDecano && nombre.StartsWith("TecnicoLab");
        bool esAdmin = !esDecano && nombre.StartsWith("Administrativo");
        bool esLimpieza = !esDecano && nombre.StartsWith("Limpieza");

        IdentidadPersona id;
        if (esDecano)
        {
            id = IdentidadPersona.AsignarDecano(go, "Decano");
            npc.ConfigurarPuntuacionRescate(CategoriaRescateNPC.Decano, id.Puntos);
        }
        else if (esSeguridad)
        {
            id = IdentidadPersona.Asignar(go, "Seguridad de la FICCT", color);
            npc.ConfigurarPuntuacionRescate(CategoriaRescateNPC.Seguridad, id.Puntos);
        }
        else if (esDocente)
        {
            string rolDoc = nombre.Contains("Herido") ? "Docente de la FICCT (herido)" : "Docente de la FICCT";
            id = IdentidadPersona.Asignar(go, rolDoc, color);
            npc.ConfigurarPuntuacionRescate(CategoriaRescateNPC.Docente, id.Puntos);
        }
        else if (esTecnico)
        {
            id = IdentidadPersona.Asignar(go, "Técnico de Laboratorio", color);
            npc.ConfigurarPuntuacionRescate(CategoriaRescateNPC.TecnicoLab, id.Puntos);
        }
        else if (esAdmin)
        {
            id = IdentidadPersona.Asignar(go, "Administrativo de la FICCT", color);
            npc.ConfigurarPuntuacionRescate(CategoriaRescateNPC.Administrativo, id.Puntos);
        }
        else if (esLimpieza)
        {
            id = IdentidadPersona.Asignar(go, "Personal de Limpieza", color);
            npc.ConfigurarPuntuacionRescate(CategoriaRescateNPC.Limpieza, id.Puntos);
        }
        else
        {
            string rolAlu = nombre.StartsWith("Herido") ? "Estudiante (herido)" : "Estudiante de la FICCT";
            id = IdentidadPersona.Asignar(go, rolAlu, color);
            npc.ConfigurarPuntuacionRescate(CategoriaRescateNPC.Alumno, id.Puntos);
        }

        FiguraPersona.VestirNPC(go, id);
        go.AddComponent<InventarioPersona>().GenerarAlAzar(esDocente || esDecano || esAdmin || esSeguridad);
        go.AddComponent<CaidaNPC>();

        // Cada persona aguanta distinto corriendo.
        SistemaEstamina est = go.GetComponent<SistemaEstamina>();
        if (est == null) est = go.AddComponent<SistemaEstamina>();
        est.AplicarResistencia(id.Resistencia);
        MotorMovimientoNavMesh motorNpc = go.GetComponent<MotorMovimientoNavMesh>();
        if (motorNpc != null) motorNpc.AsignarEstamina(est);
        ultimoCreado = go;
        return 1;
    }

    static Color ColorAlumno()
    {
        Color[] paleta =
        {
            new Color(0.25f, 0.45f, 0.85f), new Color(0.2f, 0.65f, 0.45f), new Color(0.55f, 0.35f, 0.7f),
            new Color(0.85f, 0.5f, 0.3f), new Color(0.4f, 0.4f, 0.45f), new Color(0.75f, 0.75f, 0.8f),
        };
        return paleta[Random.Range(0, paleta.Length)];
    }

    // ─────────────────────────────── Fuego, humo y daños ───────────────────────────────

    Fuego CrearFuego(Vector3 posicion, bool grande, float escala)
    {
        GameObject prefab = Resources.Load<GameObject>("FICCT/Fuego");
        if (prefab == null)
        {
            Debug.LogError("DirectorHistoriaFICCT: falta Assets/Resources/FICCT/Fuego.prefab");
            return null;
        }

        if (Physics.Raycast(posicion + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            posicion = hit.point;
        }

        GameObject go = Instantiate(prefab, posicion, Quaternion.identity);
        go.name = grande ? "Fuego_Grande_Historia" : "Fuego_Pequeno_Historia";
        Fuego fuego = go.GetComponent<Fuego>();
        fuego.ConfigurarCategoria(grande ? CategoriaTamanoFuego.GrandeInapagable : CategoriaTamanoFuego.PequenoApagable, escala);

        // Las personas con NavMesh rodean el fuego (o recalculan ruta si bloquea un pasillo).
        BoxCollider box = go.GetComponent<BoxCollider>();
        NavMeshObstacle obs = go.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = box != null ? box.center : Vector3.up * 0.75f;
        obs.size = box != null ? box.size : new Vector3(1.2f, 1.5f, 1.2f);
        obs.carving = true;
        obs.carveOnlyStationary = false;

        fuego.Encender();
        return fuego;
    }

    /// <summary>Suelta humo de golpe alrededor de un punto (lo propaga <see cref="SistemaHumo"/>).</summary>
    void SoltarHumo(float bx, float by, float bzPiso, float radio, float cantidad)
    {
        SistemaHumo humo = SistemaHumo.Instancia;
        for (float dx = -radio; dx <= radio; dx += 2f)
            for (float dy = -radio; dy <= radio; dy += 2f)
            {
                if (dx * dx + dy * dy > radio * radio) continue;
                humo.Agregar(CoordenadasFICCT.B(bx + dx, by + dy, bzPiso + 1f), cantidad);
            }
    }

    void RomperVentanasCerca(Vector3 centro, float radio)
    {
        foreach (VentanaRompible v in FindObjectsByType<VentanaRompible>())
        {
            if (v != null && v.EstaVivo && Vector3.Distance(v.transform.position, centro) < radio)
            {
                v.RecibirDano(new InfoDano(999f, TipoDano.Derrumbe, gameObject, true, v.transform.position,
                    (v.transform.position - centro).normalized));
            }
        }
    }

    void MarcarSenales(string fragmentoNombre, EstadoSenalSalida estado)
    {
        foreach (ControladorSenalSalida s in FindObjectsByType<ControladorSenalSalida>())
        {
            if (s.name.Contains(fragmentoNombre))
            {
                s.CambiarEstado(estado);
            }
        }
    }

    IEnumerator ParpadearLuces(float duracion)
    {
        List<Light> luces = new List<Light>();
        foreach (Light l in edificio.GetComponentsInChildren<Light>())
        {
            if (l.name == "LuzPuntual_Normal" && l.enabled) luces.Add(l);
        }

        float fin = Time.time + duracion;
        while (Time.time < fin)
        {
            bool encendidas = Random.value > 0.5f;
            foreach (Light l in luces) if (l != null) l.enabled = encendidas;
            yield return new WaitForSeconds(Random.Range(0.05f, 0.2f));
        }
        foreach (Light l in luces) if (l != null) l.enabled = true;
    }

    void CrearDestello(Vector3 pos, Color color, float intensidad, float rango, float duracion)
    {
        GameObject go = new GameObject("Destello_Explosion");
        go.transform.position = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = rango;
        l.intensity = intensidad;
        StartCoroutine(ApagarDestello(l, intensidad, duracion));
    }

    IEnumerator ApagarDestello(Light l, float intensidad, float duracion)
    {
        float t = 0f;
        while (t < duracion && l != null)
        {
            t += Time.deltaTime;
            l.intensity = intensidad * (1f - t / duracion);
            yield return null;
        }
        if (l != null) Destroy(l.gameObject);
    }

    // ─────────────────────────────── Guía y HUD ───────────────────────────────

    void EstablecerObjetivo(Vector3 punto)
    {
        objetivo = punto;
        hayObjetivo = true;
        proximoCalculoRuta = 0f;
    }

    void Update()
    {
        if (jugador == null)
        {
            return;
        }

        if (alphaFlash > 0f) alphaFlash = Mathf.Max(0f, alphaFlash - Time.deltaTime * 0.9f);

        // Antes del accidente el tablero del laboratorio zumba y suelta chispas de vez en cuando.
        if ((fase == Fase.Llegada || fase == Fase.EnAula) && fuenteTablero != null && Time.time >= proximaChispa)
        {
            proximaChispa = Time.time + Random.Range(6f, 16f);
            CrearDestello(posTablero + Random.insideUnitSphere * 0.3f, new Color(0.6f, 0.75f, 1f), 5f, 4f, 0.12f);
            fuenteTablero.PlayOneShot(SonidosSintetizados.Chispazo(), 0.25f);
        }

        // Avisos al cambiar de piso
        if (fase != Fase.Intro)
        {
            int piso = CoordenadasFICCT.PisoDeAltura(jugador.position.y);
            if (piso != ultimoPisoJugador)
            {
                if (ultimoPisoJugador > 0)
                {
                    DecirSinEsperar($"— Piso {piso} —", 1.8f);
                }
                ultimoPisoJugador = piso;

                if (piso == 3 && fase == Fase.Llegada && !avisoOlorMostrado)
                {
                    avisoOlorMostrado = true;
                    DecirSinEsperar("Tú: (Huele a plástico quemado… viene del laboratorio de cómputo.)", 4f);
                }
            }
        }

        // Ruta por NavMesh hacia el objetivo (pasa por escaleras, puertas, etc.)
        if (hayObjetivo && navMeshListo && Time.time >= proximoCalculoRuta)
        {
            proximoCalculoRuta = Time.time + 0.4f;
            siguienteEsquina = objetivo;
            if (NavMesh.SamplePosition(jugador.position, out NavMeshHit desde, 3f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(objetivo, out NavMeshHit hasta, 5f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(desde.position, hasta.position, NavMesh.AllAreas, ruta))
            {
                Vector3[] esquinas = ruta.corners;
                for (int i = 0; i < esquinas.Length; i++)
                {
                    if (Vector3.Distance(esquinas[i], jugador.position) > 2.5f)
                    {
                        siguienteEsquina = esquinas[i] + Vector3.up * 1.2f;
                        break;
                    }
                }
            }
        }
    }

    void LateUpdate()
    {
        RevisarRefrescoNavMesh();
        // Dentro del humo la visibilidad cae mucho.
        if (saludJugador != null && saludJugador.EstaEnHumo)
        {
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.28f, 0.27f, 0.26f);
            float objetivoDensidad = controlador.EstaAgachado ? 0.06f : 0.12f;
            RenderSettings.fogDensity = Mathf.MoveTowards(RenderSettings.fogDensity, objetivoDensidad, Time.deltaTime * 0.05f);
        }
    }

    void PrepararEstilos()
    {
        if (estiloIntro != null) return;

        texturaFondo = Texture2D.whiteTexture;
        estiloIntro = new GUIStyle(GUI.skin.label) { fontSize = 26, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        estiloIntro.normal.textColor = new Color(0.9f, 0.9f, 0.88f);
        estiloTitulo = new GUIStyle(estiloIntro) { fontSize = 20, fontStyle = FontStyle.Italic };
        estiloTitulo.normal.textColor = new Color(1f, 0.75f, 0.4f);
        estiloPanel = new GUIStyle(GUI.skin.box) { fontSize = 17, alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true, padding = new RectOffset(12, 12, 10, 10) };
        estiloPanel.normal.textColor = Color.white;
        estiloSub = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter, wordWrap = true, fontStyle = FontStyle.Bold };
        estiloSub.normal.textColor = Color.white;
        estiloMarcador = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        estiloMarcador.normal.textColor = new Color(1f, 0.85f, 0.2f);
        estiloPequeno = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.LowerCenter };
        estiloPequeno.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
    }

    void OnGUI()
    {
        EscalaUI.Aplicar();
        PrepararEstilos();

        // Flash blanco de la explosión
        if (alphaFlash > 0f)
        {
            GUI.color = new Color(1f, 0.95f, 0.85f, alphaFlash);
            GUI.DrawTexture(new Rect(0, 0, EscalaUI.Ancho, EscalaUI.Alto), texturaFondo);
            GUI.color = Color.white;
        }

        if (fase == Fase.Intro)
        {
            DibujarIntro();
            return;
        }

        if (alphaNegro > 0f)
        {
            GUI.color = new Color(0f, 0f, 0f, alphaNegro);
            GUI.DrawTexture(new Rect(0, 0, EscalaUI.Ancho, EscalaUI.Alto), texturaFondo);
            GUI.color = Color.white;
        }

        if (HUDSupervivencia.PanelAbierto) DibujarPanelObjetivo();
        // El marcador (punto amarillo con los metros) se ve siempre, salvo en la cámara de muertes / resultados
        if (!EstiloHUD.Oculto) DibujarMarcador();

        // Diálogos: solo el texto, como subtítulos de película
        if (!string.IsNullOrEmpty(subtitulo) && Time.time < subtituloHasta && !EstiloHUD.Oculto)
        {
            Rect r = new Rect(EscalaUI.Ancho * 0.15f, EscalaUI.Alto - 150f, EscalaUI.Ancho * 0.7f, 60f);
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), subtitulo, estiloSub);
            GUI.color = Color.white;
            GUI.Label(r, subtitulo, estiloSub);
        }
    }

    void DibujarIntro()
    {
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(0, 0, EscalaUI.Ancho, EscalaUI.Alto), texturaFondo);
        GUI.color = Color.white;

        float y = EscalaUI.Alto * 0.22f;
        for (int i = 0; i <= lineasVisibles && i < lineasIntro.Length; i++)
        {
            string linea = lineasIntro[i];
            if (i == lineasVisibles) linea = linea.Substring(0, Mathf.Clamp(caracteresLineaActual, 0, linea.Length));
            GUI.Label(new Rect(EscalaUI.Ancho * 0.1f, y, EscalaUI.Ancho * 0.8f, 40f), linea, i < 2 ? estiloTitulo : estiloIntro);
            y += 40f;
        }

        string estado;
        if (!navMeshListo)
        {
            float progreso = operacionNavMesh != null ? operacionNavMesh.progress : 0f;
            estado = $"Preparando el edificio… {Mathf.RoundToInt(progreso * 100f)}%";
        }
        else
        {
            estado = introTerminada ? "Pulsa [ESPACIO] para comenzar" : "";
        }
        GUI.Label(new Rect(0, EscalaUI.Alto - 120f, EscalaUI.Ancho, 40f), estado, estiloTitulo);
        GUI.Label(new Rect(0, EscalaUI.Alto - 60f, EscalaUI.Ancho, 40f),
            "TAB: objetivo, misiones y controles",
            estiloPequeno);
    }

    void DibujarPanelObjetivo()
    {
        if (CamaraMuertes.Activa || SistemaRelevoJugador.SecuenciaActiva) return;
        int piso = CoordenadasFICCT.PisoDeAltura(jugador.position.y);
        string titulo, cuerpo, pie = $"Piso {piso}";
        Color acento = EstiloHUD.Acento;
        switch (fase)
        {
            case Fase.Llegada:
                float ahora = Mathf.Min(HoraDelDia.Hora + 0.05f + (Time.time - tiempoInicioLlegada) / 1800f, HoraExamen - 1f / 60f);
                titulo = "OBJETIVO";
                cuerpo = $"Llega al <b>Aula Norte 2</b> del <b>4.º piso</b>.\nExamen de Sistemas Operativos a las {Reloj(HoraExamen)}.";
                pie = $"{Reloj(ahora)}   ·   Piso {piso} de 4";
                acento = EstiloHUD.Resistencia;
                break;
            case Fase.EnAula:
                titulo = "EN EL AULA";
                cuerpo = "<b>Aula Norte 2</b> (4.º piso)\nRepasando para el examen de Sistemas Operativos.";
                pie = $"Piso {piso} de 4";
                acento = EstiloHUD.Resistencia;
                break;
            case Fase.Incendio:
                return;
            case Fase.Catastrofe:
            default:
                float restante = 0f;
                if (GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.TiempoLimiteSegundos > 0f)
                {
                    restante = Mathf.Max(0f, GestorSimulacro.Instancia.TiempoLimiteSegundos - GestorSimulacro.Instancia.TiempoEvacuacion);
                }
                titulo = "SAL DEL EDIFICIO";
                cuerpo = "Llega al <b>Punto de Encuentro</b> en el patio.\nAyuda a quien puedas por el camino.";
                string reloj = $"{Mathf.FloorToInt(restante / 60f)}:{Mathf.FloorToInt(restante % 60f):00}";
                bool urgente = restante < 60f;
                pie = $"<color={(urgente ? "#ff6a5a" : "#ffcc66")}><b>Colapso en {reloj}</b></color>   ·   Piso {piso}";
                if (urgente) acento = Color.Lerp(new Color(1f, 0.35f, 0.3f), Color.white, Mathf.PingPong(Time.time * 2f, 0.4f));
                break;
        }

        // Sin cajas ni fondos: solo texto blanco con sombra
        Rect r = new Rect(26f, 26f, 420f, 118f);
        acento.a = 1f;
        EstiloHUD.Etiqueta(new Rect(r.x + 14f, r.y, 400f, 22f), titulo, EstiloHUD.Estilo(12, FontStyle.Bold), new Color(1f, 0.77f, 0.35f));
        GUIStyle s = EstiloHUD.Estilo(17);
        s.wordWrap = true;
        EstiloHUD.Etiqueta(new Rect(r.x + 14f, r.y + 24f, 400f, 52f), cuerpo, s, Color.white);
        s.wordWrap = false;
        EstiloHUD.Etiqueta(new Rect(r.x + 14f, r.y + 80f, 400f, 22f), pie, EstiloHUD.Estilo(14), new Color(0.82f, 0.83f, 0.84f));
    }

    void DibujarMarcador()
    {
        if (!hayObjetivo || Camera.main == null)
        {
            return;
        }

        Camera cam = Camera.main;
        Vector3 pantalla = cam.WorldToScreenPoint(siguienteEsquina);
        bool detras = pantalla.z < 0f;
        Vector2 enGui = EscalaUI.DesdePantalla(pantalla);
        float x = enGui.x, y = enGui.y;
        if (detras)
        {
            x = EscalaUI.Ancho - x;
            y = EscalaUI.Alto - 40f;
        }

        float margen = 40f;
        bool fueraDePantalla = detras || x < margen || x > EscalaUI.Ancho - margen || y < margen || y > EscalaUI.Alto - margen;
        x = Mathf.Clamp(x, margen, EscalaUI.Ancho - margen);
        y = Mathf.Clamp(y, margen, EscalaUI.Alto - margen);

        float distancia = Vector3.Distance(jugador.position, objetivo);
        string icono = fueraDePantalla ? (x < EscalaUI.Ancho * 0.5f ? "◄" : "►") : "◆";
        GUI.Label(new Rect(x - 60f, y - 24f, 120f, 26f), icono, estiloMarcador);
        GUI.Label(new Rect(x - 60f, y, 120f, 22f), $"{Mathf.RoundToInt(distancia)} m", estiloMarcador);
    }

    static Vector3 Plano(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
