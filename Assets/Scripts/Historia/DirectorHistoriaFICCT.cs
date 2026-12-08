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
///  3. EN EL AULA  El docente te recibe… se siente un olor a cable quemado… un temblor…
///  4. CATÁSTROFE  ¡Explosión en el laboratorio del 3.er piso! Vidrios estallan, se cortan las luces,
///               suena la alarma, cae parte del techo y empieza el fuego.
///  5. ESCAPE    El fuego y el humo se propagan piso por piso. La escalera principal se derrumba,
///               luego el vestíbulo arde. Hay que rescatar heridos y llegar al patio antes del colapso.
///
/// Lo crea automáticamente <see cref="ArranqueEscenarioFICCT"/>: no hay que configurar nada en la escena.
/// </summary>
public class DirectorHistoriaFICCT : MonoBehaviour
{
    enum Fase { Intro, Llegada, EnAula, Catastrofe, Escape }

    [Header("Tiempos")]
    [SerializeField] float minutosHastaColapso = 7f;
    [Tooltip("Si el jugador tarda demasiado en llegar al aula, la catástrofe ocurre igual (segundos).")]
    [SerializeField] float segundosMaximosAntesDeCatastrofe = 360f;

    static readonly string[] lineasIntro =
    {
        "FICCT — Facultad de Ingeniería en Ciencias de la Computación y Telecomunicaciones",
        "Jueves 12 de diciembre · 18:47",
        "",
        "Llegas tarde al segundo parcial de Sistemas Operativos.",
        "El examen es a las 19:00 en el Aula Norte 2, en el 4.º piso.",
        "",
        "Nadie sabe que, en el laboratorio de cómputo del 3.er piso,",
        "un tablero eléctrico lleva semanas recalentándose…",
    };

    // ── Estado ──
    Fase fase = Fase.Intro;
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
    GUIStyle estiloIntro, estiloTitulo, estiloPanel, estiloSub, estiloMarcador, estiloPequeno;
    Texture2D texturaFondo;

    // ─────────────────────────────── Arranque ───────────────────────────────

    public void Inicializar(GameObject raizEdificio)
    {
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
        fuenteSirena.volume = 0.18f;

        // Durante la intro el jugador no se mueve.
        controlador.enabled = false;

        ReubicarFuegosDeLaEscena();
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
                           n.StartsWith("Puerta_") || n.StartsWith("Vidrio_") || n.StartsWith("Obstaculo_");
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
        yield return Decir("Tú: (Mierda, 18:50… tengo que subir hasta el 4.º piso.)", 4f);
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
                yield return Decir("Docente: Llega justo. Guarde el celular, el examen empieza en un minuto.", 4f);
                if (fase != Fase.EnAula) yield break;
                yield return Decir("Compañera: Oye… ¿sientes ese olor? Huele a cable quemado…", 3.5f);
                if (fase != Fase.EnAula) yield break;
                yield return Decir("Docente: Seguro es el laboratorio de abajo otra vez. Tranquilos.", 3.5f);
            }
            else
            {
                yield return Decir("Tú: (¿Qué es ese olor? Viene del laboratorio del 3.er piso…)", 3f);
            }

            if (fase == Fase.EnAula)
            {
                yield return Catastrofe(false);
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
            StartCoroutine(Catastrofe(true));
        }
    }

    // ─────────────────────────────── Catástrofe ───────────────────────────────

    IEnumerator Catastrofe(bool inmediata)
    {
        if (fase == Fase.Catastrofe || fase == Fase.Escape)
        {
            yield break;
        }
        fase = Fase.Catastrofe;
        hayObjetivo = false;

        if (!inmediata)
        {
            // Temblor previo y parpadeo de luces
            fuenteFx.PlayOneShot(SonidosSintetizados.Retumbo(2.5f), 0.9f);
            controlador.AplicarSacudida(2.5f, 2.2f);
            StartCoroutine(ParpadearLuces(2.2f));
            DecirSinEsperar("…", 2f);
            yield return new WaitForSeconds(2.2f);
        }

        // ¡EXPLOSIÓN!
        Vector3 centroLab = CoordenadasFICCT.B(-16f, 0f, CoordenadasFICCT.PisoP3 + 1f);
        fuenteFx.PlayOneShot(SonidosSintetizados.Explosion(), 1f);
        alphaFlash = 1f;
        controlador.AplicarSacudida(11f, 1.8f);
        CrearDestello(centroLab, new Color(1f, 0.6f, 0.25f), 60f, 40f, 1.2f);
        // La explosión revienta de verdad los muros y la fachada del laboratorio.
        EdificioDestructible.Explosion(centroLab, 10f, 950f, gameObject);

        // Si nadie disparó la alarma, la catástrofe la dispara.
        if (GestorEmergencia.Instancia != null && !GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            GestorEmergencia.Instancia.IniciarEmergencia();
        }
        HumoAmbiente humo = FindAnyObjectByType<HumoAmbiente>();
        if (humo != null) humo.Activar();

        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.ConfigurarTiempoLimite(minutosHastaColapso * 60f);
        }

        // Focos iniciales en el laboratorio del 3.er piso
        CrearFuego(CoordenadasFICCT.B(-16f, -2f, CoordenadasFICCT.PisoP3), true, 3.2f);
        CrearFuego(CoordenadasFICCT.B(-20f, 10f, CoordenadasFICCT.PisoP3), true, 2.6f);
        CrearFuego(CoordenadasFICCT.B(-9f, -14f, CoordenadasFICCT.PisoP3), false, 1.2f);
        CrearFuego(CoordenadasFICCT.B(2f, -8f, CoordenadasFICCT.PisoP3), false, 1.1f);
        CrearHumo(-16f, 4f, CoordenadasFICCT.PisoP3, 24f, 56f, 10f);

        // Vidrios que estallan por la onda expansiva (laboratorio y cerca del jugador)
        RomperVentanasCerca(centroLab, 22f);
        RomperVentanasCerca(jugador.position, 9f);

        yield return new WaitForSeconds(0.6f);
        if (eventos != null)
        {
            eventos.ForzarDesprendimientoCerca();
        }

        fuenteSirena.clip = SonidosSintetizados.Sirena();
        fuenteSirena.Play();

        yield return Decir("¡¡EXPLOSIÓN EN EL LABORATORIO DEL 3.er PISO!!", 3f);
        fuenteFx.PlayOneShot(SonidosSintetizados.Crujido(), 0.8f);
        if (eventos != null) eventos.ForzarCaidaLuminaria();
        yield return Decir("Docente: ¡TODOS AFUERA! ¡Agáchense si hay humo y bajen por las escaleras!", 3.5f);
        yield return Decir("Compañera: No… no puedo moverme… (está en shock: guíala con [E])", 3.5f);

        fase = Fase.Escape;
        EstablecerObjetivo(puntoEncuentro.position);
        StartCoroutine(PropagacionDelDesastre());
    }

    IEnumerator PropagacionDelDesastre()
    {
        float p2 = CoordenadasFICCT.PisoP2, p3 = CoordenadasFICCT.PisoP3, p4 = CoordenadasFICCT.PisoP4, p1 = CoordenadasFICCT.PisoP1;

        yield return Esperar(25f);
        CrearFuego(CoordenadasFICCT.B(-16f, 0f, p4), true, 3f);
        CrearFuego(CoordenadasFICCT.B(4f, -22f, p4), false, 1.2f);
        CrearHumo(0f, 0f, p4, 56f, 98f, 6f);
        CrearHumo(0f, 0f, p3, 56f, 98f, 5f);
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
        CrearFuego(CoordenadasFICCT.B(-12f, -5f, p2), true, 2.4f);
        CrearFuego(CoordenadasFICCT.B(5f, 10f, p2), false, 1.2f);
        CrearHumo(0f, 0f, p2, 56f, 98f, 4f);
        Aviso("El fuego se propaga al 2.º piso.", TipoIndicacion.Advertencia);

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

    void GenerarPersonas()
    {
        GameObject prefab = Resources.Load<GameObject>("FICCT/Persona");
        if (prefab == null)
        {
            Debug.LogError("DirectorHistoriaFICCT: falta Assets/Resources/FICCT/Persona.prefab");
            return;
        }

        Transform contenedor = new GameObject("Personas_FICCT").transform;
        float p1 = CoordenadasFICCT.PisoP1, p2 = CoordenadasFICCT.PisoP2, p3 = CoordenadasFICCT.PisoP3, p4 = CoordenadasFICCT.PisoP4;
        int creadas = 0;

        // Tu curso en el Aula Norte 2 (4.º piso)
        creadas += Crear<NPCEvacuador>(prefab, contenedor, "Docente", 2f, 47.5f, p4, new Color(0.15f, 0.18f, 0.25f), 1.2f);
        for (int i = 0; i < 5; i++)
        {
            creadas += Crear<NPCEvacuador>(prefab, contenedor, $"Companero_{i + 1}", -1f + i * 2.2f, 42f + (i % 2) * 2.5f, p4, ColorAlumno(), 1.5f);
        }
        creadas += Crear<NPCDesorientado>(prefab, contenedor, "Companera_EnShock", 5f, 44.5f, p4, new Color(0.95f, 0.78f, 0.18f), 1f);

        // Pasillos y aulas de cada piso (el pasillo central está en X = 5)
        float[] pasillo = { -30f, -8f, 12f, 26f };
        float[] pisos = { p1, p2, p3, p4 };
        for (int piso = 0; piso < 4; piso++)
        {
            int cantidad = piso == 3 ? 3 : 4;
            for (int i = 0; i < cantidad; i++)
            {
                creadas += Crear<NPCEvacuador>(prefab, contenedor, $"Persona_P{piso + 1}_{i + 1}", 5f + Random.Range(-1f, 1f),
                    pasillo[i % pasillo.Length] + Random.Range(-2f, 2f), pisos[piso], ColorAlumno(), 7f);
            }
        }
        creadas += Crear<NPCEvacuador>(prefab, contenedor, "Persona_Auditorio", -16f, 4f, p1, ColorAlumno(), 4f);
        creadas += Crear<NPCEvacuador>(prefab, contenedor, "Persona_Laboratorio", -16f, -6f, p3, ColorAlumno(), 4f);

        // Persona desorientada en el 2.º piso
        creadas += Crear<NPCDesorientado>(prefab, contenedor, "Persona_Desorientada_P2", 5f, -20f, p2, new Color(0.95f, 0.78f, 0.18f), 2f);

        // Heridos / atrapados (requieren al jugador)
        creadas += Crear<NPCAtrapadoHerido>(prefab, contenedor, "Herido_LabRedes_P4", -7.5f, 14.5f, p4, new Color(0.92f, 0.25f, 0.25f), 0.5f);
        creadas += Crear<NPCAtrapadoHerido>(prefab, contenedor, "Herido_AulaNorte1_P3", -18.6f, 43.5f, p3, new Color(0.92f, 0.25f, 0.25f), 0.5f);
        creadas += Crear<NPCAtrapadoHerido>(prefab, contenedor, "Herido_AulaOeste_P2", -14f, 20.5f, p2, new Color(0.92f, 0.25f, 0.25f), 0.5f);

        Debug.Log($"DirectorHistoriaFICCT: {creadas} personas generadas en los 4 pisos.");
    }

    int Crear<T>(GameObject prefab, Transform contenedor, string nombre, float bx, float by, float bz, Color color, float radioRutina)
        where T : NPCBase
    {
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

        // Identidad (nombre, fecha de nacimiento) y figura humana en lugar de la cápsula.
        string rol = nombre.StartsWith("Docente") ? "Docente de la FICCT"
                   : nombre.StartsWith("Herido") ? "Estudiante (herido)"
                   : "Estudiante de la FICCT";
        IdentidadPersona id = IdentidadPersona.Asignar(go, rol, color);
        FiguraPersona.VestirNPC(go, id);
        go.AddComponent<InventarioPersona>().GenerarAlAzar(rol.StartsWith("Docente"));
        go.AddComponent<CaidaNPC>();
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

    void CrearHumo(float bx, float by, float bzPiso, float tamX, float tamY, float danoPorSegundo)
    {
        GameObject go = new GameObject("ZonaHumo_Historia");
        go.transform.position = CoordenadasFICCT.B(bx, by, bzPiso + 2.2f);
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = CoordenadasFICCT.Tamano(tamX, tamY, 4.4f);
        ZonaHumo zona = go.AddComponent<ZonaHumo>();
        zona.Configurar(danoPorSegundo, false, true);
        zona.ActivarZonaHumo();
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
        PrepararEstilos();

        // Flash blanco de la explosión
        if (alphaFlash > 0f)
        {
            GUI.color = new Color(1f, 0.95f, 0.85f, alphaFlash);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), texturaFondo);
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
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), texturaFondo);
            GUI.color = Color.white;
        }

        DibujarPanelObjetivo();
        DibujarMarcador();

        if (!string.IsNullOrEmpty(subtitulo) && Time.time < subtituloHasta)
        {
            Rect r = new Rect(Screen.width * 0.15f, Screen.height - 190f, Screen.width * 0.7f, 60f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(r, texturaFondo);
            GUI.color = Color.white;
            GUI.Label(r, subtitulo, estiloSub);
        }
    }

    void DibujarIntro()
    {
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), texturaFondo);
        GUI.color = Color.white;

        float y = Screen.height * 0.22f;
        for (int i = 0; i <= lineasVisibles && i < lineasIntro.Length; i++)
        {
            string linea = lineasIntro[i];
            if (i == lineasVisibles) linea = linea.Substring(0, Mathf.Clamp(caracteresLineaActual, 0, linea.Length));
            GUI.Label(new Rect(Screen.width * 0.1f, y, Screen.width * 0.8f, 40f), linea, i < 2 ? estiloTitulo : estiloIntro);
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
        GUI.Label(new Rect(0, Screen.height - 120f, Screen.width, 40f), estado, estiloTitulo);
        GUI.Label(new Rect(0, Screen.height - 60f, Screen.width, 40f),
            "WASD mover · Shift correr · Ctrl/C agacharse · Espacio saltar · E interactuar · F agarrar · Clic der. lanzar · Clic izq. usar herramienta",
            estiloPequeno);
    }

    void DibujarPanelObjetivo()
    {
        string texto;
        int piso = CoordenadasFICCT.PisoDeAltura(jugador.position.y);
        switch (fase)
        {
            case Fase.Llegada:
                int minutos = 50 + Mathf.FloorToInt((Time.time - tiempoInicioLlegada) / 30f);
                texto = $"<b>OBJETIVO</b>\nLlega al <b>Aula Norte 2</b> del <b>4.º piso</b>.\nExamen de Sistemas Operativos a las 19:00.\n\n" +
                        $"Hora: 18:{Mathf.Min(minutos, 59):00}   ·   Estás en el piso {piso}";
                break;
            case Fase.EnAula:
            case Fase.Catastrofe:
                texto = "<b>…</b>";
                break;
            default:
                float restante = 0f;
                if (GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.TiempoLimiteSegundos > 0f)
                {
                    restante = Mathf.Max(0f, GestorSimulacro.Instancia.TiempoLimiteSegundos - GestorSimulacro.Instancia.TiempoEvacuacion);
                }
                string reloj = $"{Mathf.FloorToInt(restante / 60f)}:{Mathf.FloorToInt(restante % 60f):00}";
                string color = restante < 60f ? "#ff5555" : "#ffcc66";
                texto = $"<b>OBJETIVO</b>\n¡Sal del edificio y llega al <b>Punto de Encuentro</b> en el patio!\n" +
                        $"Rescata a los heridos [E] · Apaga fuegos pequeños con extintor\n\n" +
                        $"<color={color}><b>Colapso estructural en {reloj}</b></color>   ·   Piso {piso}";
                break;
        }

        GUI.Box(new Rect(16f, 16f, 470f, 130f), texto, estiloPanel);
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
        float x = pantalla.x, y = Screen.height - pantalla.y;
        if (detras)
        {
            x = Screen.width - x;
            y = Screen.height - 40f;
        }

        float margen = 40f;
        bool fueraDePantalla = detras || x < margen || x > Screen.width - margen || y < margen || y > Screen.height - margen;
        x = Mathf.Clamp(x, margen, Screen.width - margen);
        y = Mathf.Clamp(y, margen, Screen.height - margen);

        float distancia = Vector3.Distance(jugador.position, objetivo);
        string icono = fueraDePantalla ? (x < Screen.width * 0.5f ? "◄" : "►") : "◆";
        GUI.Label(new Rect(x - 60f, y - 24f, 120f, 26f), icono, estiloMarcador);
        GUI.Label(new Rect(x - 60f, y, 120f, 22f), $"{Mathf.RoundToInt(distancia)} m", estiloMarcador);
    }

    static Vector3 Plano(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
