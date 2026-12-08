using System;
using UnityEngine;

/// <summary>
/// Componente modular de resistencia física para correr.
/// Puede añadirse tanto al jugador como a NPCs para limitar cuánto tiempo pueden esprintar.
/// </summary>
public class SistemaEstamina : MonoBehaviour
{
    [Header("Configuración de Estamina")]
    [SerializeField] float estaminaMaxima = 100f;
    [SerializeField] float consumoPorSegundo = 22f;
    [SerializeField] float regeneracionPorSegundo = 16f;
    [SerializeField] float retrasoRegeneracion = 1.1f;
    [SerializeField] float umbralRecuperacionAgotado = 25f;

    public float EstaminaActual { get; private set; }
    public float EstaminaMaxima => estaminaMaxima;
    public float Porcentaje => estaminaMaxima > 0f ? EstaminaActual / estaminaMaxima : 0f;
    public bool EstaAgotado { get; private set; }

    public event Action<float, float> AlCambiarEstamina;
    public event Action<bool> AlCambiarEstadoAgotado;

    float temporizadorSinConsumir;

    void Awake()
    {
        EstaminaActual = estaminaMaxima;
    }

    /// <summary>Resistencia de la persona: más estamina, gasta menos y se recupera más rápido (o lo contrario).</summary>
    public void AplicarResistencia(float factor)
    {
        factor = Mathf.Clamp(factor, 0.4f, 1.8f);
        estaminaMaxima = 100f * Mathf.Lerp(1f, factor, 0.6f);
        consumoPorSegundo = 22f / factor;
        regeneracionPorSegundo = 16f * factor;
        EstaAgotado = false;
        EstablecerEstamina(estaminaMaxima);
        AlCambiarEstamina?.Invoke(EstaminaActual, estaminaMaxima);
    }

    public bool TieneEstaminaParaCorrer()
    {
        return !EstaAgotado && EstaminaActual > 0.1f;
    }

    /// <summary>
    /// Consume resistencia mientras la entidad corre. El multiplicador permite que situaciones
    /// como el humo o heridas drenen la estamina más rápido.
    /// </summary>
    public void Consumir(float deltaTime, float multiplicadorSituacional = 1f)
    {
        temporizadorSinConsumir = 0f;
        float gasto = consumoPorSegundo * Mathf.Max(0.1f, multiplicadorSituacional) * deltaTime;
        EstablecerEstamina(EstaminaActual - gasto);

        if (EstaminaActual <= 0.01f && !EstaAgotado)
        {
            EstaAgotado = true;
            AlCambiarEstadoAgotado?.Invoke(true);
        }
    }

    /// <summary>
    /// Regenera resistencia cuando la entidad camina o está quieta.
    /// </summary>
    public void Regenerar(float deltaTime, float multiplicadorRegen = 1f)
    {
        if (EstaminaActual >= estaminaMaxima)
        {
            return;
        }

        temporizadorSinConsumir += deltaTime;
        if (temporizadorSinConsumir < retrasoRegeneracion)
        {
            return;
        }

        float ganancia = regeneracionPorSegundo * Mathf.Max(0f, multiplicadorRegen) * deltaTime;
        EstablecerEstamina(EstaminaActual + ganancia);

        if (EstaAgotado && EstaminaActual >= umbralRecuperacionAgotado)
        {
            EstaAgotado = false;
            AlCambiarEstadoAgotado?.Invoke(false);
        }
    }

    public void RestaurarCompleta()
    {
        EstaAgotado = false;
        EstablecerEstamina(estaminaMaxima);
        AlCambiarEstadoAgotado?.Invoke(false);
    }

    /// <summary>Recupera resistencia de golpe (comer, beber agua). Sale del estado agotado.</summary>
    public void Recuperar(float cantidad)
    {
        EstablecerEstamina(EstaminaActual + cantidad);
        if (EstaAgotado && EstaminaActual >= umbralRecuperacionAgotado)
        {
            EstaAgotado = false;
            AlCambiarEstadoAgotado?.Invoke(false);
        }
    }

    void EstablecerEstamina(float nuevoValor)
    {
        float ajustado = Mathf.Clamp(nuevoValor, 0f, estaminaMaxima);
        if (!Mathf.Approximately(ajustado, EstaminaActual))
        {
            EstaminaActual = ajustado;
            AlCambiarEstamina?.Invoke(EstaminaActual, estaminaMaxima);
        }
    }
}
