using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Puerta cuya cerradura o marco se deformó por el incendio/emergencia y NO abre al presionar [E].
/// El jugador tiene dos formas realistas de superarla con el tubo metálico arrancado:
/// 1) Romper su panel de vidrio (<see cref="VidrioPuertaAtascada"/>) de un tubazo para pasar agachado/a través del marco.
/// 2) O golpear 3 veces la cerradura/hoja de la puerta con el tubo hasta reventar el pestillo y abrirla de golpe.
/// </summary>
public class PuertaAtascada : ObjetoInteractuableBase, IDanable
{
    [Header("Configuración de Puerta Atascada")]
    [SerializeField] Transform bisagra;
    [SerializeField] VidrioPuertaAtascada panelVidrio;
    [SerializeField] Collider colisionadorHojaCompleta;
    [SerializeField] float resistenciaCerradura = 165f;
    [SerializeField] float anguloAbiertaForzada = 95f;

    float vidaCerradura;
    bool pasoDesbloqueado;
    bool abiertaPorFuerza;
    float tiempoForcejeo;
    float ultimoAvisoEmpujon = -10f;
    Quaternion rotOriginal;
    Quaternion rotForzada;
    NavMeshObstacle obstaculoNavMesh;

    public float VidaActual => vidaCerradura;
    public float VidaMaxima => resistenciaCerradura;
    public bool EstaVivo => !abiertaPorFuerza;
    public bool PasoDesbloqueado => pasoDesbloqueado;

    void Reset()
    {
        verboAccion = "Intentar abrir";
        nombreObjeto = "puerta";
        usoUnico = false;
    }

    void Awake()
    {
        if (bisagra == null)
        {
            bisagra = transform;
        }

        if (colisionadorHojaCompleta == null)
        {
            colisionadorHojaCompleta = GetComponent<Collider>();
        }

        if (panelVidrio == null)
        {
            panelVidrio = GetComponentInChildren<VidrioPuertaAtascada>();
        }
        if (panelVidrio != null)
        {
            panelVidrio.VincularPuerta(this);
        }

        vidaCerradura = resistenciaCerradura;
        rotOriginal = bisagra.localRotation;
        rotForzada = Quaternion.AngleAxis(anguloAbiertaForzada, EjeVerticalLocal()) * rotOriginal;

        obstaculoNavMesh = GetComponent<NavMeshObstacle>();
    }

    Vector3 EjeVerticalLocal()
    {
        Transform padre = bisagra.parent;
        return padre != null ? padre.InverseTransformDirection(Vector3.up).normalized : Vector3.up;
    }

    /// <summary>El jugador choca con la puerta trabada: forcejea y avisa (con cooldown).</summary>
    public void NotificarEmpujon()
    {
        if (abiertaPorFuerza || pasoDesbloqueado || Time.time - ultimoAvisoEmpujon < 3f)
        {
            return;
        }
        ultimoAvisoEmpujon = Time.time;
        tiempoForcejeo = 0.35f;
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "Esta puerta está TRABADA. Rómpela: arranca un tubo de la pared [Mantén E] o lánzale objetos pesados [F] + [Clic Der.].",
            TipoIndicacion.Advertencia,
            4f);
    }

    public void VincularVidrio(VidrioPuertaAtascada vidrio)
    {
        panelVidrio = vidrio;
        if (panelVidrio != null)
        {
            panelVidrio.VincularPuerta(this);
        }
    }

    void Update()
    {
        if (abiertaPorFuerza)
        {
            bisagra.localRotation = Quaternion.Slerp(bisagra.localRotation, rotForzada, Time.deltaTime * 8f);
            return;
        }

        if (tiempoForcejeo > 0f)
        {
            tiempoForcejeo -= Time.deltaTime;
            float sacudida = Mathf.Sin(Time.time * 55f) * 3.2f * Mathf.Clamp01(tiempoForcejeo * 4f);
            bisagra.localRotation = Quaternion.AngleAxis(sacudida, EjeVerticalLocal()) * rotOriginal;
        }
        else
        {
            bisagra.localRotation = rotOriginal;
        }
    }

    public override string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (abiertaPorFuerza)
        {
            return "Puerta forzada abierta";
        }

        if (pasoDesbloqueado)
        {
            return "Vidrio roto — Pasa agachado [Ctrl/C] o golpea el marco para reventar la puerta";
        }

        GestorHerramientasJugador gestor = interactor != null ? interactor.GetComponent<GestorHerramientasJugador>() : null;
        if (gestor != null && gestor.HerramientaActiva is HerramientaContundente)
        {
            return "[Clic Izq.] Romper vidrio de la puerta atascada con el tubo";
        }

        return "[E] Puerta (parece trabada)";
    }

    protected override void EjecutarInteraccion(InteractorJugador interactor)
    {
        if (abiertaPorFuerza)
        {
            return;
        }

        tiempoForcejeo = 0.42f;

        if (pasoDesbloqueado)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                "El vidrio ya está roto: pasa por el hueco agachándote con [Ctrl] o [C].",
                TipoIndicacion.InstruccionControl,
                3.5f);
            return;
        }

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡La cerradura está atascada por la emergencia! Arranca un tubo metálico [Mantén E] y rompe el vidrio de la puerta con [Clic Izq.].",
            TipoIndicacion.Advertencia,
            4.8f);
    }

    /// <summary>
    /// Llamado automáticamente cuando el jugador rompe el <see cref="VidrioPuertaAtascada"/> con el tubo.
    /// </summary>
    public void NotificarVidrioRoto()
    {
        if (pasoDesbloqueado)
        {
            return;
        }

        pasoDesbloqueado = true;

        // Desactiva el colisionador completo de la hoja cerrada para que el jugador (y los NPCs rescatados) puedan cruzar por el vano roto
        if (colisionadorHojaCompleta != null)
        {
            colisionadorHojaCompleta.enabled = false;
        }

        if (obstaculoNavMesh != null)
        {
            obstaculoNavMesh.enabled = false;
        }

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Rompiste el vidrio de la puerta atascada! Ya puedes cruzar al otro lado.",
            TipoIndicacion.MisionCumplida,
            4f);
    }

    public void RecibirDano(InfoDano info)
    {
        if (abiertaPorFuerza || info.Tipo != TipoDano.Contundente)
        {
            return;
        }

        // Si golpea el marco pero la puerta tiene un vidrio intacto, rompe primero el vidrio de un golpe directo
        if (panelVidrio != null && panelVidrio.EstaVivo)
        {
            panelVidrio.RecibirDano(info);
            return;
        }

        tiempoForcejeo = 0.3f;
        vidaCerradura -= info.Cantidad;
        if (vidaCerradura <= 0f)
        {
            vidaCerradura = 0f;
            abiertaPorFuerza = true;
            pasoDesbloqueado = true;
            if (obstaculoNavMesh != null)
            {
                obstaculoNavMesh.enabled = false;
            }
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                "¡Reventaste la cerradura trabada a tubazos!",
                TipoIndicacion.MisionCumplida,
                3.5f);
        }
    }

    public void Prender(float duracion = -1f, float danoQuemaduraPorSegundo = -1f) { }

    /// <summary>
    /// Varias personas empujan/forcejean la puerta a la vez (órdenes a NPCs ayudantes).
    /// Devuelve true cuando la puerta cede.
    /// </summary>
    public bool AplicarFuerzaGrupal(float cantidad)
    {
        if (abiertaPorFuerza)
        {
            return true;
        }

        tiempoForcejeo = 0.25f;
        vidaCerradura -= cantidad;
        if (vidaCerradura > 0f)
        {
            return false;
        }

        vidaCerradura = 0f;
        abiertaPorFuerza = true;
        pasoDesbloqueado = true;
        if (obstaculoNavMesh != null)
        {
            obstaculoNavMesh.enabled = false;
        }
        if (colisionadorHojaCompleta != null)
        {
            colisionadorHojaCompleta.enabled = false;
        }
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Entre todos forzaron la puerta trabada!",
            TipoIndicacion.MisionCumplida,
            3.5f);
        return true;
    }

    public bool AbiertaPorFuerza => abiertaPorFuerza;
}

/// <summary>
/// Panel amplio de vidrio templado montado en una <see cref="PuertaAtascada"/>.
/// Al recibir un golpe contundente con el tubo metálico se hace añicos y habilita el paso por la puerta trabada.
/// </summary>
public class VidrioPuertaAtascada : ElementoDestructibleBase
{
    [SerializeField] PuertaAtascada puertaPropietaria;

    void Reset()
    {
        vidaMaxima = 45f;
        nombreElemento = "vidrio de puerta atascada";
        requiereHerramientaContundente = true;
        cantidadFragmentos = 16;
        colorFragmento = new Color(0.60f, 0.90f, 0.98f, 0.70f);
        tamanoFragmento = new Vector3(0.20f, 0.22f, 0.03f);
        fuerzaExplosionFragmentos = 5.5f;
    }

    protected override void Awake()
    {
        if (vidaMaxima > 55f)
        {
            vidaMaxima = 45f;
        }
        base.Awake();
        if (puertaPropietaria == null)
        {
            puertaPropietaria = GetComponentInParent<PuertaAtascada>();
        }
    }

    public void VincularPuerta(PuertaAtascada puerta)
    {
        puertaPropietaria = puerta;
    }

    protected override void AlRomperseCompletamente(TipoDano causa)
    {
        if (puertaPropietaria != null)
        {
            puertaPropietaria.NotificarVidrioRoto();
        }
    }
}
