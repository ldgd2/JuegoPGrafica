using UnityEngine;

/// <summary>
/// Puerta interactuable con [E] capaz de contener o frenar la propagación de humo y fuego
/// entre aulas y pasillos cuando se cierra.
/// </summary>
public class PuertaCortafuego : ObjetoInteractuableBase
{
    [Header("Movimiento de Puerta")]
    [SerializeField] Transform bisagra;
    [SerializeField] bool abiertaInicialmente = true;
    [SerializeField] float anguloAbierta = 90f;
    [SerializeField] float anguloCerrada = 0f;
    [SerializeField] float velocidadGiro = 6f;

    [Header("Contención de Humo")]
    [Tooltip("Si es true, cerrar esta puerta cuenta para la misión de frenar el humo.")]
    [SerializeField] bool esPuertaCriticaDeHumo = true;

    bool estaAbierta;
    bool yaContabilizadaEnMision;
    Quaternion rotacionObjetivo;

    public bool EstaAbierta => estaAbierta;
    public bool EstaCerrada => !estaAbierta;

    void Reset()
    {
        verboAccion = "Cerrar";
        nombreObjeto = "puerta para frenar el humo";
        usoUnico = false;
    }

    void Awake()
    {
        if (bisagra == null)
        {
            bisagra = transform;
        }

        estaAbierta = abiertaInicialmente;
        ActualizarRotacionObjetivo(inmediato: true);
    }

    public void ConfigurarInicial(bool abiertaAlInicio, float angAbierta = 90f, float angCerrada = 0f, bool criticaHumo = true)
    {
        if (bisagra == null)
        {
            bisagra = transform;
        }
        abiertaInicialmente = abiertaAlInicio;
        anguloAbierta = angAbierta;
        anguloCerrada = angCerrada;
        esPuertaCriticaDeHumo = criticaHumo;
        estaAbierta = abiertaAlInicio;
        ActualizarRotacionObjetivo(inmediato: true);
    }

    void Update()
    {
        if (bisagra != null)
        {
            bisagra.localRotation = Quaternion.Slerp(bisagra.localRotation, rotacionObjetivo, Time.deltaTime * velocidadGiro);
        }
    }

    public override string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        string accion = estaAbierta ? "Cerrar" : "Abrir";
        string extra = (estaAbierta && esPuertaCriticaDeHumo) ? " (frenar humo)" : "";
        return $"[E] {accion} puerta{extra}";
    }

    protected override void EjecutarInteraccion(InteractorJugador interactor)
    {
        estaAbierta = !estaAbierta;
        ActualizarRotacionObjetivo(inmediato: false);

        if (!estaAbierta && esPuertaCriticaDeHumo && !yaContabilizadaEnMision)
        {
            yaContabilizadaEnMision = true;
            MisionCerrarPuertasHumo mision = FindAnyObjectByType<MisionCerrarPuertasHumo>();
            if (mision != null)
            {
                mision.RegistrarPuertaCerrada();
            }
            else
            {
                GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                    "Puerta cerrada: se reducirá el avance del humo en este sector.",
                    TipoIndicacion.Informativa,
                    3.5f);
            }
        }
    }

    void ActualizarRotacionObjetivo(bool inmediato)
    {
        float angulo = estaAbierta ? anguloAbierta : anguloCerrada;
        rotacionObjetivo = Quaternion.Euler(0f, angulo, 0f);
        if (inmediato && bisagra != null)
        {
            bisagra.localRotation = rotacionObjetivo;
        }
    }
}

/// <summary>
/// Misión extra: cerrar puertas estratégicas para contener el avance del humo en los pisos de la FICCT.
/// </summary>
public class MisionCerrarPuertasHumo : MisionBase
{
    [SerializeField] int puertasPorCerrar = 1;
    int puertasCerradas;

    void Reset()
    {
        tituloMision = "Cerrar puertas contra el humo";
        descripcionMision = "Cierra las puertas críticas con [E] para frenar la propagación del humo.";
        esObligatoriaParaExito = false;
    }

    public void RegistrarPuertaCerrada()
    {
        if (Estado != EstadoMision.EnProgreso)
        {
            return;
        }

        puertasCerradas++;
        NotificarCambio();

        if (puertasCerradas >= puertasPorCerrar)
        {
            CompletarMision();
        }
    }

    public override string ObtenerProgresoTexto()
    {
        return $"{puertasCerradas}/{puertasPorCerrar}";
    }
}
