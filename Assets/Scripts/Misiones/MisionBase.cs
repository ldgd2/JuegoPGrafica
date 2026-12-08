using System;
using UnityEngine;
using UnityEngine.Events;

public enum EstadoMision
{
    EnProgreso,
    Completada,
    Fallida
}

/// <summary>
/// Clase base abstracta para todas las misiones del simulacro de incendio (salvar personas,
/// activar pulsador de alarma, cerrar puertas cortafuego, revisar aulas vacías, etc.).
/// </summary>
public abstract class MisionBase : MonoBehaviour
{
    [Header("Datos de Misión")]
    [SerializeField] protected string tituloMision = "Misión de Emergencia";
    [TextArea(2, 3)]
    [SerializeField] protected string descripcionMision = "Completa el objetivo durante la evacuación.";
    [SerializeField] protected bool esObligatoriaParaExito = true;

    [Header("Eventos")]
    [SerializeField] protected UnityEvent alCompletarEvento;
    [SerializeField] protected UnityEvent alFallarEvento;

    public string Titulo => tituloMision;
    public string Descripcion => descripcionMision;
    public bool EsObligatoria => esObligatoriaParaExito;
    public EstadoMision Estado { get; protected set; } = EstadoMision.EnProgreso;
    public bool EstaCompletada => Estado == EstadoMision.Completada;

    public event Action<MisionBase> AlActualizarMision;

    /// <summary>Textos de una misión creada por código (AddComponent no llama a Reset()).</summary>
    public void ConfigurarTextos(string titulo, string descripcion, bool obligatoria)
    {
        tituloMision = titulo;
        descripcionMision = descripcion;
        esObligatoriaParaExito = obligatoria;
    }

    protected virtual void Start()
    {
        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.RegistrarMision(this);
        }
        IniciarMision();
    }

    public virtual void IniciarMision()
    {
        Estado = EstadoMision.EnProgreso;
        NotificarCambio();
    }

    public abstract string ObtenerProgresoTexto();

    public virtual string ObtenerResumenHUD()
    {
        string prog = ObtenerProgresoTexto();
        return string.IsNullOrEmpty(prog) ? tituloMision : $"{tituloMision} ({prog})";
    }

    protected void CompletarMision()
    {
        if (Estado != EstadoMision.EnProgreso)
        {
            return;
        }

        Estado = EstadoMision.Completada;
        alCompletarEvento?.Invoke();
        NotificarCambio();

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"Misión cumplida: {tituloMision}",
            TipoIndicacion.MisionCumplida,
            4.5f);
    }

    public void FallarMision(string razon = "")
    {
        if (Estado != EstadoMision.EnProgreso)
        {
            return;
        }

        Estado = EstadoMision.Fallida;
        alFallarEvento?.Invoke();
        NotificarCambio();

        if (!string.IsNullOrEmpty(razon))
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"Misión fallida ({tituloMision}): {razon}",
                TipoIndicacion.Advertencia,
                4.5f);
        }
    }

    protected void NotificarCambio()
    {
        AlActualizarMision?.Invoke(this);
    }
}
