using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Interfaz polimórfica para cualquier elemento con el que el jugador pueda interactuar pulsando [E]:
/// personas heridas o desorientadas, extintores, pulsadores de alarma, puertas cortafuego, etc.
/// </summary>
public interface IInteractuable
{
    /// <summary>Texto contextual que se muestra en la mira (ej. "[E] Guiar persona herida").</summary>
    string ObtenerTextoIndicacion(InteractorJugador interactor);

    /// <summary>Evalúa si la interacción está disponible en este momento.</summary>
    bool PuedeInteractuar(InteractorJugador interactor);

    /// <summary>Ejecuta la acción polimórfica al pulsar la tecla de interacción.</summary>
    void Interactuar(InteractorJugador interactor);
}

/// <summary>
/// Clase base abstracta para objetos interactuables del escenario.
/// Proporciona gestión común de uso único, enfriamiento, sonido y eventos de Inspector.
/// </summary>
public abstract class ObjetoInteractuableBase : MonoBehaviour, IInteractuable
{
    [Header("Interacción Base")]
    [SerializeField] protected string verboAccion = "Interactuar";
    [SerializeField] protected string nombreObjeto = "Objeto";
    [SerializeField] protected bool usoUnico = false;
    [SerializeField] protected float tiempoEnfriamiento = 0.25f;
    [SerializeField] protected AudioSource sonidoInteraccion;
    [SerializeField] protected UnityEvent alInteractuarEvento;

    protected bool yaUsado;
    float ultimoUso = -99f;

    public bool YaFueUsado => yaUsado;

    public virtual string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor))
        {
            return ObtenerTextoNoDisponible(interactor);
        }
        return $"[E] {verboAccion} {nombreObjeto}".Trim();
    }

    protected virtual string ObtenerTextoNoDisponible(InteractorJugador interactor) => string.Empty;

    public virtual bool PuedeInteractuar(InteractorJugador interactor)
    {
        if (usoUnico && yaUsado)
        {
            return false;
        }

        if (Time.time - ultimoUso < tiempoEnfriamiento)
        {
            return false;
        }

        return CondicionAdicionalInteraccion(interactor);
    }

    protected virtual bool CondicionAdicionalInteraccion(InteractorJugador interactor) => true;

    public void Interactuar(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor))
        {
            return;
        }

        ultimoUso = Time.time;
        yaUsado = true;

        if (sonidoInteraccion != null)
        {
            sonidoInteraccion.Play();
        }

        EjecutarInteraccion(interactor);
        alInteractuarEvento?.Invoke();
    }

    /// <summary>
    /// Acción concreta definida por cada subclase (abrir/cerrar puerta, activar alarma, recoger extintor, etc.).
    /// </summary>
    protected abstract void EjecutarInteraccion(InteractorJugador interactor);
}
