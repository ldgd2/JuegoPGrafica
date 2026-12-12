using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Categorías de personajes para la puntuación al ponerlos a salvo.
/// </summary>
public enum CategoriaRescateNPC
{
    Alumno = 0,
    Limpieza = 1,
    Administrativo = 2,
    TecnicoLab = 3,
    Docente = 4,
    Seguridad = 5,
    Decano = 6
}

/// <summary>
/// Estados posibles del ciclo de vida de un NPC durante el simulacro en la FICCT.
/// </summary>
public enum EstadoNPC
{
    RutinaNormal,
    Evacuando,
    Desorientado,
    AtrapadoOHerido,
    SiguiendoJugador,
    ASalvo,
    Incapacitado
}

/// <summary>
/// Clase base abstracta para todas las personas (NPCs) del edificio de la FICCT.
/// Gestiona polimórficamente:
/// 1) Actividad previa a la alarma (caminar por pasillos, entrar y salir de aulas).
/// 2) Variación individual de velocidades empleando <see cref="MotorMovimientoNavMesh"/>.
/// 3) Respuesta automática al sonar la alarma y recálculo de ruta ante <see cref="BloqueoRuta"/>.
/// 4) Llegada al Punto de Encuentro (patio) y registro en <see cref="GestorSimulacro"/>.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public abstract class NPCBase : MonoBehaviour
{
    [Header("Referencias de Navegación y Cuerpo (Compatible con Persona.prefab)")]
    [SerializeField] protected Transform puntoEncuentro;
    [SerializeField] protected Transform cuerpo;
    [SerializeField] protected float alturaRebote = 0.12f;
    [SerializeField] protected float pasosPorSegundo = 3f;

    [Header("Actividad Previa a la Alarma (Aulas y Pasillos)")]
    [Tooltip("Puntos entre aulas y pasillos. Si se deja vacío, deambulará automáticamente por su zona cercana.")]
    [SerializeField] protected Transform[] puntosRutina;
    [SerializeField] protected float radioDeambulacionAutomatica = 6.5f;
    [SerializeField] protected Vector2 rangoEsperaEnAula = new Vector2(2.0f, 5.5f);

    [Header("Variación Individual de Velocidad")]
    [SerializeField] protected Vector2 rangoVelocidadCaminar = new Vector2(1.6f, 2.5f);
    [SerializeField] protected Vector2 rangoVelocidadCorrer = new Vector2(3.8f, 5.3f);

    [Header("Rutas de Salida Opcionales")]
    [Tooltip("Salidas intermedias (ej. Salida Principal o Salida de Emergencia) antes de ir al patio.")]
    [SerializeField] protected Transform[] salidasIntermedias;

    [Header("Puntuación de Rescate")]
    [SerializeField] protected CategoriaRescateNPC categoriaRescate = CategoriaRescateNPC.Alumno;
    [SerializeField] protected int puntos = 30;

    protected MotorMovimientoNavMesh motor;
    protected SaludNPC salud;
    protected Transform objetivoJugador;

    int indiceRutinaActual;
    float temporizadorEsperaRutina;
    Vector3 origenInicial;
    bool esperandoEnPunto;
    protected bool alarmaRecibida;
    protected int indiceSalidaElegida = -1;
    protected bool pasoPorSalidaIntermedia;

    public EstadoNPC EstadoActual { get; protected set; } = EstadoNPC.RutinaNormal;
    public MotorMovimientoNavMesh Motor => motor;
    public SaludNPC Salud => salud;

    /// <summary>Indica si este NPC cuenta como rescate especial (herido, atrapado o desorientado guiado).</summary>
    public virtual bool CuentaComoRescateEspecial => false;

    /// <summary>Categoría del personaje para el cálculo de puntuación.</summary>
    public virtual CategoriaRescateNPC CategoriaRescate => categoriaRescate;

    /// <summary>Atributo de puntos que otorga salvar a esta persona (Decano 100, Seguridad 60, Docente/Admin 50, Téc. Lab 45, Limpieza 40, Alumno 30).</summary>
    public virtual int Puntos => puntos;

    /// <summary>Alias de <see cref="Puntos"/> al evacuar o rescatar al personaje.</summary>
    public virtual int PuntosAlSalvar => Puntos;

    public void ConfigurarPuntuacionRescate(CategoriaRescateNPC categoria, int cantidadPuntos)
    {
        categoriaRescate = categoria;
        puntos = Mathf.Max(0, cantidadPuntos);
    }

    /// <summary>Indica si fue asistido directamente por el jugador.</summary>
    public bool FueGuiadoPorJugador { get; protected set; }

    /// <summary>Mientras es true, el NPC obedece órdenes del jugador (<see cref="AyudanteNPC"/>) y no su IA propia.</summary>
    public bool BajoOrdenes { get; set; }

    public Transform PuntoEncuentro { get { ResolverPuntoEncuentroSiFalta(); return puntoEncuentro; } }
    public string NombreVisible
    {
        get
        {
            IdentidadPersona id = GetComponent<IdentidadPersona>();
            return id != null && !string.IsNullOrEmpty(id.Nombre) ? id.Nombre : gameObject.name.Replace('_', ' ');
        }
    }

    /// <summary>A quién sigue (jugador o compañero) cuando está en estado SiguiendoJugador.</summary>
    public Transform Guia => objetivoJugador;
    public bool EstaVivo => salud != null && salud.EstaVivo && EstadoActual != EstadoNPC.Incapacitado;

    /// <summary>True si es una persona que no puede salir sola (herida/atrapada o en shock) y aún espera ayuda.</summary>
    public virtual bool NecesitaAyuda => false;

    /// <summary>Alguien (el jugador o un compañero) lo auxilia: desde ahora sigue a 'guia'.</summary>
    public virtual bool AuxiliarPor(Transform guia)
    {
        return false;
    }

    /// <summary>Hace que siga a otra persona (ej. si su guía murió, vuelve a seguir al jugador).</summary>
    public void CambiarGuia(Transform guia)
    {
        if (EstadoActual == EstadoNPC.SiguiendoJugador)
        {
            objetivoJugador = guia;
        }
    }

    /// <summary>Retoma la evacuación por su cuenta (ej. al dejar de recibir órdenes).</summary>
    public void EvacuarPorSuCuenta(bool corriendo = true)
    {
        BajoOrdenes = false;
        alarmaRecibida = true;
        if (EstadoActual == EstadoNPC.ASalvo || EstadoActual == EstadoNPC.Incapacitado) return;
        EstadoActual = EstadoNPC.Evacuando;
        DirigirseASalidaOPatio(corriendo);
    }

    public void IrAlPuntoEncuentro(bool corriendo)
    {
        DirigirseASalidaOPatio(corriendo);
    }

    Vector2 dispersionPatio;

    protected virtual void Awake()
    {
        origenInicial = transform.position;
        dispersionPatio = Random.insideUnitCircle * 2.4f;

        motor = GetComponent<MotorMovimientoNavMesh>();
        if (motor == null)
        {
            motor = gameObject.AddComponent<MotorMovimientoNavMesh>();
        }
        motor.InicializarCuerpoVisual(cuerpo, alturaRebote, pasosPorSegundo);

        float velCam = Random.Range(rangoVelocidadCaminar.x, rangoVelocidadCaminar.y);
        float velCor = Random.Range(rangoVelocidadCorrer.x, rangoVelocidadCorrer.y);
        motor.ConfigurarVelocidadesBase(velCam, velCor);

        salud = GetComponent<SaludNPC>();
        if (salud == null)
        {
            salud = gameObject.AddComponent<SaludNPC>();
        }

        // Pequeña variación de prioridad de evasión para que 20+ agentes no se atasquen en puertas o escaleras.
        if (motor.Agente != null)
        {
            motor.Agente.avoidancePriority = Random.Range(25, 75);
        }
    }

    protected virtual void OnEnable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal += ManejarAlarmaGlobal;
        BloqueoRuta.AlBloquearseRutaGlobal += ManejarRutaBloqueadaGlobal;
    }

    protected virtual void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= ManejarAlarmaGlobal;
        BloqueoRuta.AlBloquearseRutaGlobal -= ManejarRutaBloqueadaGlobal;
    }

    protected virtual void Start()
    {
        ResolverPuntoEncuentroSiFalta();

        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.RegistrarNPC(this);
        }

        if (GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            ManejarAlarmaGlobal();
        }
        else
        {
            IniciarEstadoInicial();
        }
    }

    protected virtual void IniciarEstadoInicial()
    {
        EstadoActual = EstadoNPC.RutinaNormal;
        motor.EstablecerIntencionCorrer(false);
        ActividadNPC act = GetComponent<ActividadNPC>();
        if (act != null && act.enabled)
        {
            act.Iniciar(this, motor);
            return;
        }
        ElegirSiguienteDestinoRutina();
    }

    protected virtual void Update()
    {
        if (EstadoActual == EstadoNPC.Incapacitado || EstadoActual == EstadoNPC.ASalvo || BajoOrdenes)
        {
            return;
        }

        if (EstadoActual == EstadoNPC.RutinaNormal)
        {
            ActualizarRutinaNormal();
        }
        else
        {
            ActualizarEnEmergencia();
            VerificarLlegadaAPuntoEncuentro();
        }
    }

    /// <summary>
    /// Compatible con el UnityEvent original de GestorEmergencia (PersonaEvacuando.Evacuar).
    /// </summary>
    public virtual void Evacuar()
    {
        ManejarAlarmaGlobal();
    }

    void ManejarAlarmaGlobal()
    {
        if (alarmaRecibida || EstadoActual == EstadoNPC.Incapacitado || EstadoActual == EstadoNPC.ASalvo)
        {
            return;
        }

        alarmaRecibida = true;
        ResolverPuntoEncuentroSiFalta();
        ActividadNPC act = GetComponent<ActividadNPC>();
        if (act != null) act.Interrumpir();
        AlSonarAlarma();
    }

    /// <summary>
    /// Actividad cotidiana antes de que suene la alarma: caminar por pasillos, entrar a aulas, hacer pausas y salir.
    /// </summary>
    protected virtual void ActualizarRutinaNormal()
    {
        ActividadNPC act = GetComponent<ActividadNPC>();
        if (act != null && act.enabled && act.Activa)
        {
            act.Tick();
            return;
        }

        if (esperandoEnPunto)
        {
            temporizadorEsperaRutina -= Time.deltaTime;
            if (temporizadorEsperaRutina <= 0f)
            {
                esperandoEnPunto = false;
                ElegirSiguienteDestinoRutina();
            }
            return;
        }

        if (motor.HaLlegadoADestino || motor.RutaBloqueadaOInvalida)
        {
            esperandoEnPunto = true;
            temporizadorEsperaRutina = Random.Range(rangoEsperaEnAula.x, rangoEsperaEnAula.y);
        }
    }

    protected void ElegirSiguienteDestinoRutina()
    {
        motor.EstablecerIntencionCorrer(false);

        if (puntosRutina != null && puntosRutina.Length > 0)
        {
            indiceRutinaActual = (indiceRutinaActual + Random.Range(1, Mathf.Max(2, puntosRutina.Length))) % puntosRutina.Length;
            Transform destino = puntosRutina[indiceRutinaActual];
            if (destino != null)
            {
                motor.IrADestino(destino.position, 0.5f);
                return;
            }
        }

        // Deambulación autónoma en NavMesh alrededor de su aula/pasillo inicial
        if (IntentarObtenerPuntoNavMeshCercano(origenInicial, radioDeambulacionAutomatica, out Vector3 puntoAleatorio))
        {
            motor.IrADestino(puntoAleatorio, 0.5f);
        }
    }

    protected bool IntentarObtenerPuntoNavMeshCercano(Vector3 centro, float radio, out Vector3 resultado)
    {
        for (int intento = 0; intento < 6; intento++)
        {
            Vector2 circulo = Random.insideUnitCircle * radio;
            Vector3 candidato = centro + new Vector3(circulo.x, 0f, circulo.y);
            if (NavMesh.SamplePosition(candidato, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            {
                resultado = hit.position;
                return true;
            }
        }

        resultado = centro;
        return false;
    }

    protected void ResolverPuntoEncuentroSiFalta()
    {
        if (puntoEncuentro != null)
        {
            return;
        }

        ZonaPuntoEncuentro zona = FindAnyObjectByType<ZonaPuntoEncuentro>();
        if (zona != null)
        {
            puntoEncuentro = zona.transform;
        }
    }

    /// <summary>Radio en el que deambula antes de la alarma (ej. alumnos dentro de su aula).</summary>
    public void ConfigurarRutina(float radio, Vector2 esperaEnPunto)
    {
        radioDeambulacionAutomatica = Mathf.Max(0.5f, radio);
        rangoEsperaEnAula = esperaEnPunto;
    }

    public void AsignarConfiguracion(Transform nuevoPuntoEncuentro, Transform[] nuevasRutasRutina = null, Transform[] nuevasSalidas = null)
    {
        if (nuevoPuntoEncuentro != null)
        {
            puntoEncuentro = nuevoPuntoEncuentro;
        }
        if (nuevasRutasRutina != null && nuevasRutasRutina.Length > 0)
        {
            puntosRutina = nuevasRutasRutina;
        }
        if (nuevasSalidas != null && nuevasSalidas.Length > 0)
        {
            salidasIntermedias = nuevasSalidas;
        }
    }

    protected void DirigirseASalidaOPatio(bool corriendo)
    {
        ResolverPuntoEncuentroSiFalta();
        motor.EstablecerIntencionCorrer(corriendo);

        if (!pasoPorSalidaIntermedia && salidasIntermedias != null && salidasIntermedias.Length > 0)
        {
            if (indiceSalidaElegida < 0 || indiceSalidaElegida >= salidasIntermedias.Length)
            {
                indiceSalidaElegida = Random.Range(0, salidasIntermedias.Length);
            }

            Transform salida = salidasIntermedias[indiceSalidaElegida];
            if (salida != null)
            {
                if (Vector3.Distance(transform.position, salida.position) <= 2.0f)
                {
                    pasoPorSalidaIntermedia = true;
                }
                else
                {
                    motor.IrADestino(salida.position, 1.2f);
                    return;
                }
            }
        }

        if (puntoEncuentro != null)
        {
            // Distribuir ligeramente la posición final en el patio para que 20+ personas no colisionen en el mismo punto exacto.
            Vector3 offsetPatio = new Vector3(dispersionPatio.x, 0f, dispersionPatio.y);
            Vector3 meta = puntoEncuentro.position + offsetPatio;
            if (NavMesh.SamplePosition(meta, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
            {
                meta = hit.position;
            }
            motor.IrADestino(meta, 1.1f);
        }
    }

    protected virtual void ManejarRutaBloqueadaGlobal(BloqueoRuta bloqueo)
    {
        if (EstadoActual != EstadoNPC.Evacuando && EstadoActual != EstadoNPC.SiguiendoJugador)
        {
            return;
        }

        // Si había elegido una salida intermedia y ahora está bloqueada, cambia a otra salida alternativa y recalcula.
        if (!pasoPorSalidaIntermedia && salidasIntermedias != null && salidasIntermedias.Length > 1)
        {
            indiceSalidaElegida = (indiceSalidaElegida + 1) % salidasIntermedias.Length;
        }

        if (EstadoActual == EstadoNPC.Evacuando)
        {
            DirigirseASalidaOPatio(corriendo: true);
        }
    }

    protected void ActualizarSeguimientoJugador(float distanciaSeguimiento, bool puedeCorrerAlSeguir)
    {
        if (objetivoJugador == null)
        {
            DirigirseASalidaOPatio(puedeCorrerAlSeguir);
            return;
        }

        // Si ya está muy cerca del punto de encuentro en el patio, completa el tramo final hacia la zona segura.
        if (puntoEncuentro != null && Vector3.Distance(transform.position, puntoEncuentro.position) < 6.5f)
        {
            DirigirseASalidaOPatio(puedeCorrerAlSeguir);
            return;
        }

        float distancia = Vector3.Distance(transform.position, objetivoJugador.position);
        if (distancia > distanciaSeguimiento)
        {
            bool correrParaAlcanzar = puedeCorrerAlSeguir && distancia > distanciaSeguimiento + 1.6f;
            motor.EstablecerIntencionCorrer(correrParaAlcanzar);
            motor.IrADestino(objetivoJugador.position, distanciaSeguimiento * 0.85f);
        }
        else
        {
            motor.EstablecerIntencionCorrer(false);
        }
    }

    void VerificarLlegadaAPuntoEncuentro()
    {
        if (puntoEncuentro == null)
        {
            return;
        }

        float dist = Vector3.Distance(transform.position, puntoEncuentro.position);
        if (dist <= 3.8f)
        {
            MarcarASalvo();
        }
    }

    public virtual void MarcarASalvo()
    {
        if (EstadoActual == EstadoNPC.ASalvo || EstadoActual == EstadoNPC.Incapacitado)
        {
            return;
        }

        EstadoActual = EstadoNPC.ASalvo;
        motor.EstablecerIntencionCorrer(false);
        motor.Detener();

        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.RegistrarNPCEvacuado(this);
        }
    }

    public virtual void NotificarIncapacitado(TipoDano causa)
    {
        EstadoActual = EstadoNPC.Incapacitado;
    }

    /// <summary>Comportamiento polimórfico al sonar la alarma de incendio.</summary>
    protected abstract void AlSonarAlarma();

    /// <summary>Actualización polimórfica en cada cuadro mientras dura la emergencia.</summary>
    protected abstract void ActualizarEnEmergencia();
}
