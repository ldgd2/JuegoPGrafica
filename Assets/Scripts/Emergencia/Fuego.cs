using System;
using UnityEngine;

public enum CategoriaTamanoFuego
{
    PequenoApagable,
    GrandeInapagable
}

/// <summary>
/// Foco de fuego polimórfico que hereda de <see cref="PeligroAmbientalBase"/>.
/// Soporta fuegos pequeños (apagables con extintor), fuegos grandes (inapagables, obligan a evacuar)
/// y crecimiento gradual con el tiempo. Mantiene compatibilidad total con Fuego.prefab y Escenario.unity.
/// </summary>
public class Fuego : PeligroAmbientalBase
{
    [Header("Partes del fuego")]
    [SerializeField] protected ParticleSystem llamas;
    [SerializeField] protected ParticleSystem humo;
    [SerializeField] protected Light luz;
    [SerializeField] protected AudioSource sonido;

    [Header("Luz")]
    [SerializeField] protected float intensidadLuz = 3f;
    [SerializeField] protected float velocidadParpadeo = 8f;

    [Header("Clasificación y Extinción (Parcial 2)")]
    [SerializeField] protected CategoriaTamanoFuego categoriaFuego = CategoriaTamanoFuego.PequenoApagable;
    [SerializeField] protected float resistenciaExtincion = 100f;
    [SerializeField] protected float regeneracionSinExtintor = 8f;

    [Header("Crecimiento con el Tiempo")]
    [SerializeField] protected bool creceConElTiempo = true;
    [SerializeField] protected float escalaMaximaCrecimiento = 1.75f;
    [SerializeField] protected float segundosParaCrecerAlMaximo = 35f;
    [Tooltip("Si un fuego pequeño crece hasta el máximo sin ser apagado, puede volverse inapagable.")]
    [SerializeField] protected bool convertirEnGrandeAlMaximo = false;

    protected float vidaFuegoActual;
    Vector3 escalaInicial;
    float progresoCrecimiento;
    float ultimoImpactoExtintor = -99f;
    float ultimoAvisoInapagable = -99f;

    public bool Encendido => EstaActivo;

    /// <summary>Todos los fuegos que existen (para el calor, los detectores y las personas).</summary>
    public static readonly System.Collections.Generic.List<Fuego> Activos = new System.Collections.Generic.List<Fuego>();
    bool apagadoSilencioso;
    public virtual bool PuedeApagarse => categoriaFuego == CategoriaTamanoFuego.PequenoApagable;
    public float PorcentajeIntensidad => resistenciaExtincion > 0f ? Mathf.Clamp01(vidaFuegoActual / resistenciaExtincion) : 1f;

    public event Action<Fuego> AlApagarseFuego;

    /// <summary>
    /// Configura un fuego creado por código: categoría (apagable o no) y escala base.
    /// </summary>
    public void ConfigurarCategoria(CategoriaTamanoFuego categoria, float escala, float segundosCrecer = 35f)
    {
        categoriaFuego = categoria;
        escalaInicial = Vector3.one * Mathf.Max(0.2f, escala);
        transform.localScale = escalaInicial;
        segundosParaCrecerAlMaximo = segundosCrecer;
        if (categoria == CategoriaTamanoFuego.GrandeInapagable)
        {
            resistenciaExtincion = 9999f;
        }
        vidaFuegoActual = resistenciaExtincion;

        // Que las partículas escalen con el objeto.
        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        if (luz != null)
        {
            luz.range *= Mathf.Max(1f, escala);
        }
    }

    protected virtual void OnEnable() { if (!Activos.Contains(this)) Activos.Add(this); }
    protected override void OnDisable() { Activos.Remove(this); base.OnDisable(); }

    protected virtual void Awake()
    {
        escalaInicial = transform.localScale;
        vidaFuegoActual = resistenciaExtincion;
        if (luz != null)
        {
            luz.enabled = false;
        }
    }

    /// <summary>
    /// La llama el evento "Al Iniciar Emergencia" de GestorEmergencia o el PropagadorFuego.
    /// </summary>
    public virtual void Encender()
    {
        if (EstaActivo)
        {
            return;
        }

        EstaActivo = true;
        vidaFuegoActual = resistenciaExtincion;
        if (llamas != null) llamas.Play();
        if (humo != null) humo.Play();
        if (luz != null) luz.enabled = true;
        if (sonido != null) sonido.Play();
        // Llamas, brasas y humo con partículas más reales (reemplazan las del prefab).
        if (GetComponent<FuegoVisual>() == null) gameObject.AddComponent<FuegoVisual>();
    }

    /// <summary>Se extingue solo (se consumió lo que ardía): sin mensaje de "apagado con éxito".</summary>
    public void ApagarSilencioso()
    {
        apagadoSilencioso = true;
        Apagar();
        apagadoSilencioso = false;
    }

    public virtual void Apagar()
    {
        if (!EstaActivo)
        {
            return;
        }

        EstaActivo = false;
        vidaFuegoActual = 0f;
        if (llamas != null) llamas.Stop();
        if (humo != null) humo.Stop();
        if (luz != null) luz.enabled = false;
        if (sonido != null) sonido.Stop();

        objetivosDentro.Clear();
        AlApagarseFuego?.Invoke(this);
        if (apagadoSilencioso) return;

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Foco de fuego extinguido con éxito!",
            TipoIndicacion.MisionCumplida,
            3f);
    }

    protected override void ActualizarPeligroActivo(float deltaTime)
    {
        // Crecimiento progresivo del fuego con el tiempo
        if (creceConElTiempo && segundosParaCrecerAlMaximo > 0.1f && Time.time - ultimoImpactoExtintor > 1.0f)
        {
            progresoCrecimiento = Mathf.Clamp01(progresoCrecimiento + deltaTime / segundosParaCrecerAlMaximo);
            if (convertirEnGrandeAlMaximo && progresoCrecimiento >= 1f && categoriaFuego == CategoriaTamanoFuego.PequenoApagable)
            {
                categoriaFuego = CategoriaTamanoFuego.GrandeInapagable;
            }
        }

        // Si el jugador dejó de rociar un fuego pequeño a medias, recupera fuerza poco a poco
        if (PuedeApagarse && Time.time - ultimoImpactoExtintor > 1.2f && vidaFuegoActual < resistenciaExtincion)
        {
            vidaFuegoActual = Mathf.Min(resistenciaExtincion, vidaFuegoActual + regeneracionSinExtintor * deltaTime);
        }

        float factorEscalaCrecimiento = Mathf.Lerp(1f, escalaMaximaCrecimiento, progresoCrecimiento);
        float factorDebilitamiento = PuedeApagarse ? Mathf.Lerp(0.35f, 1f, PorcentajeIntensidad) : 1f;
        transform.localScale = escalaInicial * (factorEscalaCrecimiento * factorDebilitamiento);

        if (luz != null)
        {
            float ruido = Mathf.PerlinNoise(Time.time * velocidadParpadeo, 0f);
            luz.intensity = intensidadLuz * factorDebilitamiento * (0.6f + 0.4f * ruido);
        }
    }

    protected override void AplicarEfectoPeligro(IDanable objetivo, float deltaTime)
    {
        // Prende en llamas tanto al jugador como a NPCs que entren al fuego
        objetivo.Prender();
    }

    /// <summary>
    /// Llamado por el Raycast del <see cref="ControladorExtintor"/> al rociar agente extintor.
    /// </summary>
    public virtual bool RecibirAgenteExtintor(float cantidadAgente)
    {
        if (!EstaActivo)
        {
            return false;
        }

        ultimoImpactoExtintor = Time.time;

        if (!PuedeApagarse)
        {
            if (Time.time - ultimoAvisoInapagable > 3.0f)
            {
                ultimoAvisoInapagable = Time.time;
                GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                    "¡Este fuego es demasiado grande! No se puede apagar con el extintor, ¡evacúa!",
                    TipoIndicacion.PeligroCritico,
                    3.5f);
            }
            return false;
        }

        vidaFuegoActual -= Mathf.Max(0f, cantidadAgente);
        if (vidaFuegoActual <= 0f)
        {
            Apagar();
        }
        return true;
    }
}

/// <summary>
/// Subclase explícita para fuegos pequeños apagables con extintor.
/// </summary>
public class FuegoPequeno : Fuego
{
    public override bool PuedeApagarse => true;

    protected override void Awake()
    {
        categoriaFuego = CategoriaTamanoFuego.PequenoApagable;
        base.Awake();
    }
}

/// <summary>
/// Subclase explícita para fuegos grandes estructurales que no pueden extinguirse y obligan a evacuar.
/// </summary>
public class FuegoGrande : Fuego
{
    public override bool PuedeApagarse => false;

    protected override void Awake()
    {
        categoriaFuego = CategoriaTamanoFuego.GrandeInapagable;
        base.Awake();
    }
}
