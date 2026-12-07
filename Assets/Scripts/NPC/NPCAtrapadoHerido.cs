using UnityEngine;

/// <summary>
/// Requerimiento 3: Persona atrapada o herida (se requieren al menos 3 en el edificio).
/// Permanece inmóvil pidiendo auxilio hasta que el jugador la encuentra y pulsa [E].
/// Al seguir al jugador utiliza <see cref="ModificadorVelocidadHerido"/>, por lo que avanza cojeando/más lento.
/// </summary>
public class NPCAtrapadoHerido : NPCBase, IInteractuable
{
    [Header("Estado de Herido / Atrapado")]
    [SerializeField] string descripcionPersona = "Persona herida";
    [SerializeField] [Range(0.2f, 0.85f)] float severidadHerida = 0.45f;
    [SerializeField] float distanciaSeguimiento = 2.2f;
    [SerializeField] bool puedeCorrerConEsfuerzo = false;
    [SerializeField] bool iniciarInclinadoEnSuelo = true;

    ModificadorVelocidadHerido modificadorHeridaInicial;
    Quaternion rotacionInicial;

    public override bool CuentaComoRescateEspecial => true;

    protected override void IniciarEstadoInicial()
    {
        EstadoActual = EstadoNPC.AtrapadoOHerido;
        rotacionInicial = transform.rotation;

        modificadorHeridaInicial = new ModificadorVelocidadHerido(
            severidadHerida,
            bloquearSprintEnCritico: !puedeCorrerConEsfuerzo);
        motor.AgregarModificador(modificadorHeridaInicial);
        motor.Detener();

        if (iniciarInclinadoEnSuelo && cuerpo != null)
        {
            cuerpo.localRotation = Quaternion.Euler(25f, 0f, 12f);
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

    public string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor))
        {
            return EstadoActual == EstadoNPC.SiguiendoJugador
                ? $"{descripcionPersona} te sigue hacia la salida"
                : string.Empty;
        }
        return $"[E] Auxiliar a {descripcionPersona} (hacer que te siga)";
    }

    public bool PuedeInteractuar(InteractorJugador interactor)
    {
        return salud.EstaVivo && EstadoActual == EstadoNPC.AtrapadoOHerido;
    }

    public void Interactuar(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor) || interactor == null)
        {
            return;
        }

        if (cuerpo != null)
        {
            cuerpo.localRotation = Quaternion.identity;
        }
        transform.rotation = rotacionInicial;

        FueGuiadoPorJugador = true;
        objetivoJugador = interactor.transform;
        EstadoActual = EstadoNPC.SiguiendoJugador;

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"Has auxiliado a {descripcionPersona}. Camina a su ritmo y llévalo al patio.",
            TipoIndicacion.MisionCumplida,
            4.5f);
    }
}
