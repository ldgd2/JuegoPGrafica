using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Salud del jugador que hereda de <see cref="SaludBase"/>.
/// Implementa mitigación polimórfica del humo al agacharse (pierde vida más rápido de pie que agachado),
/// penalización de carrera por heridas graves, efectos visuales de fuego/humo y notificación de derrota.
/// Mantiene 100% de compatibilidad con los campos serializados de Escenario.unity.
/// </summary>
public class SaludJugador : SaludBase
{
    [Header("Referencias")]
    [SerializeField] ControladorPrimeraPersona controlador;
    [SerializeField] Slider barraVida;
    [SerializeField] Image pantallaRoja;
    [SerializeField] ParticleSystem llamasEnVista;
    [SerializeField] AudioSource sonidoQuemadura;
    [SerializeField] GameObject mensajeFinal;

    [Header("Humo y Heridas")]
    [Tooltip("Factor de daño por humo cuando el jugador va agachado (de pie recibe 1.0 = 100%).")]
    [SerializeField] [Range(0.05f, 0.9f)] float multiplicadorHumoAgachado = 0.30f;
    [SerializeField] [Range(0.1f, 0.8f)] float umbralHeridaMovimiento = 0.45f;

    float temporizadorEfectoHumo;
    bool avisoHumoMostrado;
    ModificadorVelocidadHerido modificadorHerida;
    bool heridaAplicadaAlMotor;

    public bool EstaEnHumo => temporizadorEfectoHumo > 0f;

    protected override void Awake()
    {
        base.Awake();
        if (controlador == null)
        {
            controlador = GetComponent<ControladorPrimeraPersona>();
        }

        modificadorHerida = new ModificadorVelocidadHerido(0f, bloquearSprintEnCritico: true);
    }

    protected override void Start()
    {
        base.Start();

        if (barraVida != null)
        {
            barraVida.maxValue = vidaMaxima;
            barraVida.value = vida;
        }

        if (mensajeFinal != null)
        {
            mensajeFinal.SetActive(false);
        }
    }

    protected override void Update()
    {
        base.Update();

        if (!EstaVivo)
        {
            return;
        }

        if (temporizadorEfectoHumo > 0f)
        {
            temporizadorEfectoHumo = Mathf.Max(0f, temporizadorEfectoHumo - Time.deltaTime);
        }

        MostrarEfectosEstado(EstaArdiendo, EstaEnHumo);
    }

    /// <summary>
    /// Mitigación polimórfica: en el humo, el jugador pierde vida mucho más rápido de pie que agachado.
    /// </summary>
    protected override float CalcularDanoFinal(InfoDano info)
    {
        float dano = base.CalcularDanoFinal(info);

        if (info.Tipo == TipoDano.Humo)
        {
            temporizadorEfectoHumo = 0.45f;

            bool agachado = controlador != null && controlador.EstaAgachado;
            if (agachado)
            {
                dano *= multiplicadorHumoAgachado;
            }
            else if (!avisoHumoMostrado && GestorIndicaciones.Instancia != null)
            {
                avisoHumoMostrado = true;
                GestorIndicaciones.Instancia.MostrarIndicacion(
                    "¡Humo tóxico! Agáchate con [Ctrl] o [C] para perder menos vida.",
                    TipoIndicacion.PeligroCritico,
                    4.5f);
            }
        }

        return dano;
    }

    protected override void AlProcesarDano(InfoDano info, float danoAplicado)
    {
        if (barraVida != null)
        {
            barraVida.value = vida;
        }

        ActualizarModificadorHerida();
    }

    public override void Curar(float cantidad)
    {
        base.Curar(cantidad);
        if (barraVida != null)
        {
            barraVida.value = vida;
        }
        ActualizarModificadorHerida();
    }

    void ActualizarModificadorHerida()
    {
        if (controlador == null)
        {
            return;
        }

        if (PorcentajeVida < umbralHeridaMovimiento)
        {
            float severidad = 1f - (PorcentajeVida / Mathf.Max(0.05f, umbralHeridaMovimiento));
            modificadorHerida.EstablecerSeveridad(severidad);
            if (!heridaAplicadaAlMotor)
            {
                controlador.AgregarModificador(modificadorHerida);
                heridaAplicadaAlMotor = true;
            }
        }
        else if (heridaAplicadaAlMotor)
        {
            controlador.QuitarModificador(modificadorHerida);
            heridaAplicadaAlMotor = false;
        }
    }

    void MostrarEfectosEstado(bool ardiendo, bool enHumo)
    {
        if (pantallaRoja != null)
        {
            // La vida baja ya no tiñe de rojo (eso lo hace EfectoSaludBaja: blanco y negro salvo el rojo).
            // Solo el fuego y el humo dejan un velo, y nada de velo al terminar, al morir ni en la cámara de muertes.
            float alfa = 0f;
            bool sinVelo = !EstaVivo || CamaraMuertes.Activa || SistemaRelevoJugador.SecuenciaActiva ||
                           (GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.SimulacroFinalizado);
            if (sinVelo) { ardiendo = false; enHumo = false; }
            if (ardiendo)
            {
                alfa += 0.15f + Mathf.PingPong(Time.time * 2f, 0.15f);
            }
            else if (enHumo)
            {
                alfa += 0.08f + Mathf.PingPong(Time.time * 1.2f, 0.08f);
            }

            Color colorObjetivo = enHumo && !ardiendo
                ? Color.Lerp(new Color(0.8f, 0.1f, 0.1f), new Color(0.25f, 0.25f, 0.25f), 0.55f)
                : new Color(0.85f, 0.08f, 0.08f);

            colorObjetivo.a = Mathf.Clamp01(alfa);
            pantallaRoja.color = colorObjetivo;
        }

        if (llamasEnVista != null)
        {
            if (ardiendo && !llamasEnVista.isPlaying)
            {
                llamasEnVista.Play();
                if (sonidoQuemadura != null) sonidoQuemadura.Play();
            }
            else if (!ardiendo && llamasEnVista.isPlaying)
            {
                llamasEnVista.Stop();
                if (sonidoQuemadura != null) sonidoQuemadura.Stop();
            }
        }
    }

    /// <summary>El jugador pasa a controlar a otra persona: vida completa y sin efectos.</summary>
    public void Reencarnar()
    {
        RestablecerVida();
        temporizadorEfectoHumo = 0f;
        if (barraVida != null)
        {
            barraVida.maxValue = vidaMaxima;
            barraVida.value = vida;
        }
        if (heridaAplicadaAlMotor && controlador != null)
        {
            controlador.QuitarModificador(modificadorHerida);
            heridaAplicadaAlMotor = false;
        }
        MostrarEfectosEstado(false, false);
    }

    protected override void ActualizarEnEstadoMuerto()
    {
        if (GetComponent<SistemaRelevoJugador>() != null && GetComponent<SistemaRelevoJugador>().EnSecuencia)
        {
            return;
        }
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }

    protected override void AlMorir(TipoDano causa)
    {
        if (barraVida != null)
        {
            barraVida.value = 0f;
        }

        if (controlador != null)
        {
            controlador.Detener();
            controlador.enabled = false; // libera el cursor en OnDisable
        }

        if (llamasEnVista != null) llamasEnVista.Stop();
        if (sonidoQuemadura != null) sonidoQuemadura.Stop();

        // Estilo "relevo": cámara lenta con tu nombre y fechas, y luego controlas a otra persona.
        SistemaRelevoJugador relevo = GetComponent<SistemaRelevoJugador>();
        if (relevo != null && GestorSimulacro.Instancia != null && !GestorSimulacro.Instancia.SimulacroFinalizado)
        {
            relevo.AlMorirJugador(causa);
            return;
        }

        string motivo = causa == TipoDano.Humo || causa == TipoDano.Asfixia
            ? "Intoxicación por humo denso"
            : "Quemaduras graves por incendio";

        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.FinalizarPorMuerteJugador(motivo);
        }
        else if (mensajeFinal != null)
        {
            mensajeFinal.SetActive(true);
        }

        Debug.Log($"El jugador falleció durante el simulacro ({motivo}).");
    }
}
