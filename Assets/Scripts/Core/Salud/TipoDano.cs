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
    Caida,
    Electrico,   // cables pelados, tableros, baterías
    Pisoteo,     // aplastado por la multitud en pánico
    Infarto      // el corazón no aguantó el pánico
}

/// <summary>
/// Una caída solo puede matar desde una altura considerable (un tramo de escalera que colapsa, un piso que
/// cede, una ventana). Tropezar o caer de poca altura lastima, pero nunca mata ni cuenta como "muerte por caída".
/// </summary>
public static class Caidas
{
    public const float AlturaMortal = 6f;

    /// <summary>Daño de una caída: por debajo de la altura mortal deja al menos 1 punto de vida.</summary>
    public static float Dano(float altura, float dano, float vidaActual) =>
        altura >= AlturaMortal ? dano : Mathf.Min(dano, Mathf.Max(0f, vidaActual - 1f));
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
    /// <summary>Metros que cayó (solo para daño por caída: la cámara de muertes recrea la caída).</summary>
    public float AlturaCaida;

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
        AlturaCaida = 0f;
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
