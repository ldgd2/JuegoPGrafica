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
    Quaternion rotacionBase;
    bool rotacionBaseCapturada;
    float signoGiro = 1f;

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
        CapturarRotacionBase();

        estaAbierta = abiertaInicialmente;
        ActualizarRotacionObjetivo(inmediato: true);
    }

    public void ConfigurarInicial(bool abiertaAlInicio, float angAbierta = 90f, float angCerrada = 0f, bool criticaHumo = true)
    {
        if (bisagra == null)
        {
            bisagra = transform;
        }
        CapturarRotacionBase();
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

    /// <summary>
    /// Guarda la rotación con la que vino la puerta del modelo (Blender importa con un giro de 90° en X).
    /// El giro de apertura se aplica SOBRE esa rotación, alrededor del eje vertical del mundo.
    /// </summary>
    void CapturarRotacionBase()
    {
        if (rotacionBaseCapturada || bisagra == null) return;
        rotacionBase = bisagra.localRotation;
        rotacionBaseCapturada = true;
    }

    Vector3 EjeVerticalLocal()
    {
        Transform padre = bisagra.parent;
        return padre != null ? padre.InverseTransformDirection(Vector3.up).normalized : Vector3.up;
    }

    /// <summary>
    /// Abre la puerta cuando el jugador la empuja al caminar, girando hacia el lado contrario a él.
    /// </summary>
    public bool AbrirPorEmpuje(Vector3 posicionEmpujador)
    {
        if (estaAbierta || bisagra == null)
        {
            return false;
        }

        // Elige el sentido de giro que aleja la hoja de quien empuja.
        Renderer r = GetComponentInChildren<Renderer>();
        Vector3 centroHoja = r != null ? r.bounds.center : bisagra.position;
        Vector3 brazo = centroHoja - bisagra.position;
        brazo.y = 0f;
        Vector3 haciaEmpujador = posicionEmpujador - centroHoja;
        haciaEmpujador.y = 0f;
        Vector3 conGiroPositivo = Quaternion.AngleAxis(anguloAbierta, Vector3.up) * brazo;
        signoGiro = Vector3.Dot(conGiroPositivo - brazo, haciaEmpujador) > 0f ? -1f : 1f;

        estaAbierta = true;
        ActualizarRotacionObjetivo(inmediato: false);
        return true;
    }

    void ActualizarRotacionObjetivo(bool inmediato)
    {
        CapturarRotacionBase();
        float angulo = estaAbierta ? anguloAbierta * signoGiro : anguloCerrada;
        rotacionObjetivo = Quaternion.AngleAxis(angulo, EjeVerticalLocal()) * rotacionBase;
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
