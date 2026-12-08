using UnityEngine;

/// <summary>
/// Modo de bloqueo psicológico del NPC desorientado al sonar la alarma.
/// </summary>
public enum ModoDesorientacion
{
    QuedarseQuietoEnShock,
    DeambularDesorientado
}

/// <summary>
/// Requerimiento 2: Persona que al sonar la alarma entra en pánico, se desorienta o se queda quieta
/// sin poder evacuar por sí sola hasta que el jugador interactúa con ella [E] y la guía hacia la salida.
/// </summary>
public class NPCDesorientado : NPCBase, IInteractuable
{
    [Header("Comportamiento Desorientado")]
    [SerializeField] string nombrePersona = "Estudiante desorientado";
    [SerializeField] ModoDesorientacion modoPanico = ModoDesorientacion.QuedarseQuietoEnShock;
    [SerializeField] float distanciaSeguimiento = 2.0f;
    [SerializeField] float radioConfusion = 3.2f;

    ModificadorVelocidadPanico modificadorShock;
    Vector3 puntoDondeEntroEnPanico;
    float temporizadorConfusion;

    public override bool CuentaComoRescateEspecial => true;
    public override bool NecesitaAyuda => EstaVivo && EstadoActual == EstadoNPC.Desorientado;

    public override bool AuxiliarPor(Transform guia)
    {
        if (!NecesitaAyuda || guia == null)
        {
            return false;
        }

        if (modificadorShock != null)
        {
            motor.QuitarModificador(modificadorShock);
            modificadorShock = null;
        }

        FueGuiadoPorJugador = true;
        objetivoJugador = guia;
        EstadoActual = EstadoNPC.SiguiendoJugador;
        return true;
    }

    protected override void AlSonarAlarma()
    {
        EstadoActual = EstadoNPC.Desorientado;
        puntoDondeEntroEnPanico = transform.position;

        if (modoPanico == ModoDesorientacion.QuedarseQuietoEnShock)
        {
            modificadorShock = new ModificadorVelocidadPanico(0f, paralizado: true);
            motor.AgregarModificador(modificadorShock);
            motor.Detener();
        }
        else
        {
            modificadorShock = new ModificadorVelocidadPanico(0.75f, paralizado: false);
            motor.AgregarModificador(modificadorShock);
            temporizadorConfusion = 0.1f;
        }
    }

    protected override void ActualizarEnEmergencia()
    {
        if (EstadoActual == EstadoNPC.Desorientado)
        {
            if (modoPanico == ModoDesorientacion.QuedarseQuietoEnShock)
            {
                // Pequeño giro nervioso mirando alrededor buscando ayuda.
                float giroNervioso = Mathf.Sin(Time.time * 4.5f) * 35f * Time.deltaTime;
                transform.Rotate(0f, giroNervioso, 0f);
            }
            else
            {
                temporizadorConfusion -= Time.deltaTime;
                if (temporizadorConfusion <= 0f || motor.HaLlegadoADestino)
                {
                    temporizadorConfusion = Random.Range(1.4f, 2.8f);
                    if (IntentarObtenerPuntoNavMeshCercano(puntoDondeEntroEnPanico, radioConfusion, out Vector3 destinoErratico))
                    {
                        motor.EstablecerIntencionCorrer(false);
                        motor.IrADestino(destinoErratico, 0.4f);
                    }
                }
            }
        }
        else if (EstadoActual == EstadoNPC.SiguiendoJugador)
        {
            ActualizarSeguimientoJugador(distanciaSeguimiento, puedeCorrerAlSeguir: true);
        }
    }

    public string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor))
        {
            return EstadoActual == EstadoNPC.SiguiendoJugador ? $"{nombrePersona} te está siguiendo" : string.Empty;
        }
        return $"[E] Calmar y guiar a {nombrePersona}";
    }

    public bool PuedeInteractuar(InteractorJugador interactor)
    {
        return salud.EstaVivo && EstadoActual == EstadoNPC.Desorientado;
    }

    public void Interactuar(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor) || interactor == null)
        {
            return;
        }

        AuxiliarPor(interactor.transform);

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"{nombrePersona} ahora te sigue. ¡Guíalo hasta el patio de encuentro!",
            TipoIndicacion.MisionCumplida,
            4f);
    }
}
