using UnityEngine;

/// <summary>
/// Tipos de daño presentes en el simulacro de incendio de la FICCT.
/// </summary>
public enum TipoDano
{
    Generico,
    Fuego,
    Humo,
    Derrumbe,
    Asfixia
}

/// <summary>
/// Paquete de datos inmutable para describir un impacto o daño continuo.
/// </summary>
public struct InfoDano
{
    public float Cantidad;
    public TipoDano Tipo;
    public GameObject Origen;
    public bool IgnoraMitigacion;

    public InfoDano(float cantidad, TipoDano tipo = TipoDano.Generico, GameObject origen = null, bool ignoraMitigacion = false)
    {
        Cantidad = Mathf.Max(0f, cantidad);
        Tipo = tipo;
        Origen = origen;
        IgnoraMitigacion = ignoraMitigacion;
    }
}

/// <summary>
/// Interfaz polimórfica para cualquier entidad u objeto capaz de recibir daño y morir/destruirse.
/// </summary>
public interface IDanable
{
    float VidaActual { get; }
    float VidaMaxima { get; }
    bool EstaVivo { get; }

    void RecibirDano(InfoDano info);
    void Prender(float duracion = -1f, float danoQuemaduraPorSegundo = -1f);
}
