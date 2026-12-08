using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Clase base abstracta para la salud, estados de quemadura y muerte de personajes (Jugador y NPCs).
/// Emplea el patrón Método Plantilla para que cada subclase mitigue daños (ej. agacharse en el humo)
/// y reaccione a las heridas o a la muerte de forma polimórfica.
/// </summary>
public abstract class SaludBase : MonoBehaviour, IDanable
{
    [Header("Vida y Quemaduras")]
    [SerializeField] protected float vidaMaxima = 100f;
    [SerializeField] protected float danoPorSegundo = 20f;
    [SerializeField] protected float segundosEnLlamas = 2f;

    [Header("Eventos de Salud")]
    [SerializeField] protected UnityEvent alMorirEvento;

    protected float vida;
    protected float tiempoEnLlamas;
    protected float dpsQuemaduraActual;
    protected bool muerto;

    public float VidaActual => vida;
    public float VidaMaxima => vidaMaxima;
    public float PorcentajeVida => vidaMaxima > 0f ? Mathf.Clamp01(vida / vidaMaxima) : 0f;
    public bool EstaVivo => !muerto && vida > 0f;
    public bool EstaArdiendo => EstaVivo && tiempoEnLlamas > 0f;
    public TipoDano UltimaCausaDano { get; protected set; } = TipoDano.Generico;
    /// <summary>El último golpe recibido completo (quién, con qué, desde qué altura cayó).</summary>
    public InfoDano UltimoDano { get; protected set; }

    public event Action<float, float> AlCambiarVida;
    public event Action<InfoDano, float> AlRecibirDano;
    public event Action<TipoDano> AlMorirEntidad;

    protected virtual void Awake()
    {
        vida = vidaMaxima;
        dpsQuemaduraActual = danoPorSegundo;
    }

    protected virtual void Start()
    {
        vida = Mathf.Clamp(vida, 0f, vidaMaxima);
        NotificarCambioVida();
    }

    protected virtual void Update()
    {
        if (!EstaVivo)
        {
            ActualizarEnEstadoMuerto();
            return;
        }

        ProcesarQuemaduraContinua(Time.deltaTime);
    }

    /// <summary>
    /// Prende en llamas a la entidad durante unos segundos (compatible con Fuego.cs original).
    /// </summary>
    public virtual void Prender()
    {
        Prender(segundosEnLlamas, danoPorSegundo);
    }

    public virtual void Prender(float duracion, float danoQuemaduraPorSegundo = -1f)
    {
        if (!EstaVivo)
        {
            return;
        }

        float dur = duracion > 0f ? duracion : segundosEnLlamas;
        tiempoEnLlamas = Mathf.Max(tiempoEnLlamas, dur);
        dpsQuemaduraActual = danoQuemaduraPorSegundo > 0f ? danoQuemaduraPorSegundo : danoPorSegundo;
    }

    protected virtual void ProcesarQuemaduraContinua(float deltaTime)
    {
        if (tiempoEnLlamas <= 0f)
        {
            return;
        }

        tiempoEnLlamas = Mathf.Max(0f, tiempoEnLlamas - deltaTime);
        RecibirDano(new InfoDano(dpsQuemaduraActual * deltaTime, TipoDano.Fuego, null));
    }

    /// <summary>
    /// Punto único polimórfico de recepción de daño.
    /// </summary>
    public virtual void RecibirDano(InfoDano info)
    {
        if (!EstaVivo || info.Cantidad <= 0f)
        {
            return;
        }

        float danoFinal = info.IgnoraMitigacion ? info.Cantidad : CalcularDanoFinal(info);
        if (danoFinal <= 0f)
        {
            return;
        }

        UltimaCausaDano = info.Tipo;
        UltimoDano = info;
        vida = Mathf.Max(0f, vida - danoFinal);

        NotificarCambioVida();
        AlProcesarDano(info, danoFinal);
        AlRecibirDano?.Invoke(info, danoFinal);

        if (vida <= 0f)
        {
            EjecutarMuerte(info.Tipo);
        }
    }

    public virtual void Curar(float cantidad)
    {
        if (!EstaVivo || cantidad <= 0f)
        {
            return;
        }

        vida = Mathf.Min(vidaMaxima, vida + cantidad);
        NotificarCambioVida();
    }

    /// <summary>
    /// Sobrescribible por subclases para reducir o amplificar daños según postura, equipo o resistencia.
    /// </summary>
    protected virtual float CalcularDanoFinal(InfoDano info)
    {
        return info.Cantidad;
    }

    /// <summary>
    /// Gancho llamado tras descontar vida (para actualizar penalizaciones de movimiento, efectos visuales, etc.).
    /// </summary>
    protected virtual void AlProcesarDano(InfoDano info, float danoAplicado) { }

    protected virtual void ActualizarEnEstadoMuerto() { }

    protected void EjecutarMuerte(TipoDano causa)
    {
        if (muerto)
        {
            return;
        }

        muerto = true;
        vida = 0f;
        tiempoEnLlamas = 0f;
        NotificarCambioVida();

        AlMorir(causa);
        alMorirEvento?.Invoke();
        AlMorirEntidad?.Invoke(causa);
    }

    /// <summary>Vuelve a la vida con la salud completa (relevo de personaje del jugador).</summary>
    protected void RestablecerVida()
    {
        muerto = false;
        vida = vidaMaxima;
        tiempoEnLlamas = 0f;
        NotificarCambioVida();
    }

    protected void NotificarCambioVida()
    {
        AlCambiarVida?.Invoke(vida, vidaMaxima);
    }

    /// <summary>
    /// Cada subclase define su comportamiento específico al morir (pantalla de derrota, caída del NPC, etc.).
    /// </summary>
    protected abstract void AlMorir(TipoDano causa);
}
