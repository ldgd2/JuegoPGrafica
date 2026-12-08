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
    Asfixia,
    Contundente,
    Caida
}

/// <summary>
/// Paquete de datos inmutable para describir un impacto físico o daño continuo.
/// </summary>
public struct InfoDano
{
    public float Cantidad;
    public TipoDano Tipo;
    public GameObject Origen;
    public bool IgnoraMitigacion;
    public Vector3 PuntoImpacto;
    public Vector3 DireccionImpacto;

    public InfoDano(
        float cantidad,
        TipoDano tipo = TipoDano.Generico,
        GameObject origen = null,
        bool ignoraMitigacion = false,
        Vector3 puntoImpacto = default,
        Vector3 direccionImpacto = default)
    {
        Cantidad = Mathf.Max(0f, cantidad);
        Tipo = tipo;
        Origen = origen;
        IgnoraMitigacion = ignoraMitigacion;
        PuntoImpacto = puntoImpacto;
        DireccionImpacto = direccionImpacto;
    }
}

/// <summary>
/// Interfaz polimórfica para cualquier entidad u objeto destructible capaz de recibir daño.
/// </summary>
public interface IDanable
{
    float VidaActual { get; }
    float VidaMaxima { get; }
    bool EstaVivo { get; }

    void RecibirDano(InfoDano info);
    void Prender(float duracion = -1f, float danoQuemaduraPorSegundo = -1f);
}
