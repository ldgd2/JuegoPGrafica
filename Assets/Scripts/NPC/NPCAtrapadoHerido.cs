using UnityEngine;

/// <summary>
/// Requerimiento 3: Persona atrapada o herida (se requieren al menos 3 en el edificio).
/// Permanece inmóvil pidiendo auxilio hasta que el jugador la encuentra y pulsa [E].
/// Al seguir al jugador utiliza <see cref="ModificadorVelocidadHerido"/>, por lo que avanza cojeando/más lento.
/// </summary>
public class NPCAtrapadoHerido : NPCBase, IInteractuable
{
    [Header("Estado de Herido / Atrapado")]
    [SerializeField] protected string descripcionPersona = "Persona herida";
    [SerializeField] protected float severidadHerida = 0.45f;
    [SerializeField] protected float distanciaSeguimiento = 2.2f;
    [SerializeField] protected bool puedeCorrerConEsfuerzo = false;
    [SerializeField] protected bool iniciarInclinadoEnSuelo = true;

    ModificadorVelocidadHerido modificadorHeridaInicial;
    Quaternion rotacionInicial;

    [Tooltip("Segundos que aguanta desangrándose tras la catástrofe si nadie lo auxilia.")]
    [SerializeField] protected float segundosHastaDesangrarse = 300f;

    public override bool CuentaComoRescateEspecial => true;
    public override bool NecesitaAyuda => EstaVivo && EstadoActual == EstadoNPC.AtrapadoOHerido;

    protected override void IniciarEstadoInicial()
    {
        EstadoActual = EstadoNPC.AtrapadoOHerido;
        rotacionInicial = transform.rotation;

        modificadorHeridaInicial = new ModificadorVelocidadHerido(
            severidadHerida,
            bloquearSprintEnCritico: !puedeCorrerConEsfuerzo);
        motor.AgregarModificador(modificadorHeridaInicial);
        motor.Detener();

        if (iniciarInclinadoEnSuelo)
        {
            PersonaAnimada persona = PersonaAnimada.De(this);
            if (persona != null) persona.Tendido = true;           // tirado en el suelo
            else if (cuerpo != null) cuerpo.localRotation = Quaternion.Euler(25f, 0f, 12f);
        }
    }

    protected override void AlSonarAlarma()
    {
        // Si aún no fue rescatado, continúa atrapado esperando que el jugador lo encuentre.
        if (EstadoActual != EstadoNPC.SiguiendoJugador && EstadoActual != EstadoNPC.ASalvo)
        {
            EstadoActual = EstadoNPC.AtrapadoOHerido;
            motor.Detener();
        }
    }

    protected override void ActualizarEnEmergencia()
    {
        if (EstadoActual == EstadoNPC.SiguiendoJugador)
        {
            ActualizarSeguimientoJugador(distanciaSeguimiento, puedeCorrerAlSeguir: puedeCorrerConEsfuerzo);
        }
    }

    protected override void Update()
    {
        if (EstadoActual == EstadoNPC.Incapacitado || EstadoActual == EstadoNPC.ASalvo)
        {
            return;
        }

        // Si nadie lo auxilia, se desangra poco a poco (puede morir si no lo rescatan a tiempo).
        if (alarmaRecibida && EstadoActual == EstadoNPC.AtrapadoOHerido && salud != null && salud.EstaVivo)
        {
            float dps = salud.VidaMaxima / Mathf.Max(30f, segundosHastaDesangrarse);
            salud.RecibirDano(new InfoDano(dps * Time.deltaTime, TipoDano.Generico, null, true));
        }

        // Permite que siga al jugador incluso si fue encontrado segundos antes de sonar la alarma.
        if (EstadoActual == EstadoNPC.SiguiendoJugador)
        {
            ActualizarSeguimientoJugador(distanciaSeguimiento, puedeCorrerAlSeguir: puedeCorrerConEsfuerzo);
            if (alarmaRecibida)
            {
                ResolverPuntoEncuentroSiFalta();
                if (puntoEncuentro != null && Vector3.Distance(transform.position, puntoEncuentro.position) <= 3.8f)
                {
                    MarcarASalvo();
                }
            }
            return;
        }

        base.Update();
    }

    public override bool AuxiliarPor(Transform guia)
    {
        if (!NecesitaAyuda || guia == null)
        {
            return false;
        }

        if (cuerpo != null)
        {
            cuerpo.localRotation = Quaternion.identity;
        }
        PersonaAnimada p3d = PersonaAnimada.De(this);
        if (p3d != null) p3d.Tendido = false;                      // se incorpora con ayuda
        transform.rotation = rotacionInicial;

        FueGuiadoPorJugador = true;
        objetivoJugador = guia;
        EstadoActual = EstadoNPC.SiguiendoJugador;
        return true;
    }

    public virtual string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor))
        {
            return EstadoActual == EstadoNPC.SiguiendoJugador
                ? $"{descripcionPersona} te sigue hacia la salida"
                : string.Empty;
        }
        return $"[E] Auxiliar a {descripcionPersona} (+{PuntosAlSalvar} pts · vida {Mathf.RoundToInt(salud.PorcentajeVida * 100f)}%)";
    }

    public bool PuedeInteractuar(InteractorJugador interactor)
    {
        return salud.EstaVivo && EstadoActual == EstadoNPC.AtrapadoOHerido;
    }

    public virtual void Interactuar(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor) || interactor == null)
        {
            return;
        }

        AuxiliarPor(interactor.transform);

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"Has auxiliado a {descripcionPersona}. Camina a su ritmo y llévalo al patio.",
            TipoIndicacion.MisionCumplida,
            4.5f);
    }
}
