using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Clase base abstracta para la locomoción de cualquier personaje del simulacro (Jugador o NPCs).
/// Centraliza la lógica de caminar, correr, agacharse, consumo de estamina y aplicación polimórfica
/// de modificadores situacionales (<see cref="IModificadorVelocidad"/>).
/// </summary>
public abstract class MotorMovimiento : MonoBehaviour
{
    [Header("Velocidades Base (m/s)")]
    [SerializeField] protected float velocidadCaminar = 3.2f;
    [SerializeField] protected float velocidadCorrer = 5.4f;

    [Header("Resistencia (Opcional)")]
    [SerializeField] protected SistemaEstamina sistemaEstamina;
    [SerializeField] protected bool buscarEstaminaAutomaticamente = true;

    protected readonly List<IModificadorVelocidad> modificadores = new List<IModificadorVelocidad>();

    public bool IntentaCorrer { get; protected set; }
    public bool EstaCorriendo { get; protected set; }
    public bool EstaAgachado { get; protected set; }
    public float VelocidadObjetivoActual { get; protected set; }
    public abstract float VelocidadRealActual { get; }
    public SistemaEstamina Estamina => sistemaEstamina;

    public event Action<bool> AlCambiarEstadoCorrer;
    public event Action<bool> AlCambiarEstadoAgachado;

    protected virtual void Awake()
    {
        if (sistemaEstamina == null && buscarEstaminaAutomaticamente)
        {
            sistemaEstamina = GetComponent<SistemaEstamina>();
        }
    }

    public void AsignarEstamina(SistemaEstamina estamina) => sistemaEstamina = estamina;

    /// <summary>
    /// Registra un modificador situacional (humo, herida, carga, agachado, pánico, etc.).
    /// </summary>
    public void AgregarModificador(IModificadorVelocidad modificador)
    {
        if (modificador != null && !modificadores.Contains(modificador))
        {
            modificadores.Add(modificador);
        }
    }

    /// <summary>
    /// Elimina un modificador situacional cuando termina el efecto.
    /// </summary>
    public void QuitarModificador(IModificadorVelocidad modificador)
    {
        if (modificador != null)
        {
            modificadores.Remove(modificador);
        }
    }

    public bool TieneModificador<T>() where T : class, IModificadorVelocidad
    {
        for (int i = 0; i < modificadores.Count; i++)
        {
            if (modificadores[i] is T)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Indica la intención de correr. El motor verificará polimórficamente si la situación lo permite.
    /// </summary>
    public virtual void EstablecerIntencionCorrer(bool deseaCorrer)
    {
        IntentaCorrer = deseaCorrer;
    }

    /// <summary>
    /// Cambia la postura agachada/de pie si la entidad lo permite.
    /// </summary>
    public virtual void EstablecerAgachado(bool agachado)
    {
        if (EstaAgachado == agachado)
        {
            return;
        }

        EstaAgachado = agachado;
        AlCambiarEstadoAgachado?.Invoke(EstaAgachado);
    }

    /// <summary>
    /// Evalúa si la entidad puede correr actualmente considerando estamina, postura y modificadores.
    /// Las subclases pueden sobrescribirlo para añadir reglas propias.
    /// </summary>
    public virtual bool PuedeCorrer()
    {
        if (EstaAgachado)
        {
            return false;
        }

        if (sistemaEstamina != null && !sistemaEstamina.TieneEstaminaParaCorrer())
        {
            return false;
        }

        for (int i = 0; i < modificadores.Count; i++)
        {
            if (!modificadores[i].PermiteCorrer(this))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Método plantilla polimórfico que calcula la velocidad final combinando caminar/correr,
    /// modificadores situacionales y consumo/regeneración de estamina.
    /// </summary>
    protected virtual float EvaluarVelocidadYCorrer(bool enMovimientoActivo, float deltaTime)
    {
        bool corriendoAhora = IntentaCorrer && enMovimientoActivo && PuedeCorrer();

        if (corriendoAhora != EstaCorriendo)
        {
            EstaCorriendo = corriendoAhora;
            AlCambiarEstadoCorrer?.Invoke(EstaCorriendo);
        }

        if (sistemaEstamina != null)
        {
            if (EstaCorriendo)
            {
                sistemaEstamina.Consumir(deltaTime, CalcularMultiplicadorCostoEstamina());
            }
            else
            {
                sistemaEstamina.Regenerar(deltaTime);
            }
        }

        float baseVel = EstaCorriendo ? ObtenerVelocidadBaseCorrer() : ObtenerVelocidadBaseCaminar();
        VelocidadObjetivoActual = baseVel * CalcularMultiplicadorTotalVelocidad();
        return VelocidadObjetivoActual;
    }

    protected virtual float ObtenerVelocidadBaseCaminar() => velocidadCaminar;

    protected virtual float ObtenerVelocidadBaseCorrer() => velocidadCorrer;

    public virtual float CalcularMultiplicadorTotalVelocidad()
    {
        float factor = 1f;
        for (int i = 0; i < modificadores.Count; i++)
        {
            factor *= Mathf.Max(0f, modificadores[i].ObtenerMultiplicadorVelocidad(this));
        }
        return factor;
    }

    public virtual float CalcularMultiplicadorCostoEstamina()
    {
        float factor = 1f;
        for (int i = 0; i < modificadores.Count; i++)
        {
            factor *= Mathf.Max(0.1f, modificadores[i].ObtenerMultiplicadorCostoEstamina(this));
        }
        return factor;
    }

    public void ConfigurarVelocidadesBase(float nuevaVelCaminar, float nuevaVelCorrer)
    {
        velocidadCaminar = Mathf.Max(0.1f, nuevaVelCaminar);
        velocidadCorrer = Mathf.Max(velocidadCaminar, nuevaVelCorrer);
    }

    public abstract void Detener();
}
