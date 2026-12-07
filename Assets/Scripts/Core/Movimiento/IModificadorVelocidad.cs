using UnityEngine;

/// <summary>
/// Contrato polimórfico para modificar la velocidad o la capacidad de correr
/// de cualquier entidad que herede de <see cref="MotorMovimiento"/> (Jugador o NPCs)
/// según la situación actual (humo, heridas, agachado, carga, pánico, etc.).
/// </summary>
public interface IModificadorVelocidad
{
    /// <summary>Identificador legible del modificador.</summary>
    string NombreModificador { get; }

    /// <summary>Factor multiplicador sobre la velocidad base (ej. 0.6f reduce un 40%).</summary>
    float ObtenerMultiplicadorVelocidad(MotorMovimiento motor);

    /// <summary>Indica si en esta situación la entidad tiene permitido correr.</summary>
    bool PermiteCorrer(MotorMovimiento motor);

    /// <summary>Factor adicional de consumo de estamina al correr bajo este estado (1 = normal).</summary>
    float ObtenerMultiplicadorCostoEstamina(MotorMovimiento motor);
}

/// <summary>
/// Clase base polimórfica para modificadores de velocidad en tiempo de ejecución.
/// Permite crear variaciones situacionales sobrescribiendo solo lo necesario.
/// </summary>
public abstract class ModificadorVelocidadBase : IModificadorVelocidad
{
    public abstract string NombreModificador { get; }

    public virtual float ObtenerMultiplicadorVelocidad(MotorMovimiento motor) => 1f;

    public virtual bool PermiteCorrer(MotorMovimiento motor) => true;

    public virtual float ObtenerMultiplicadorCostoEstamina(MotorMovimiento motor) => 1f;
}

/// <summary>
/// Modificador aplicado al agacharse: reduce velocidad e impide esprintar,
/// pero permite respirar mejor bajo el humo.
/// </summary>
public class ModificadorVelocidadAgachado : ModificadorVelocidadBase
{
    readonly float factorAgachado;

    public override string NombreModificador => "Agachado";

    public ModificadorVelocidadAgachado(float factorAgachado = 0.55f)
    {
        this.factorAgachado = Mathf.Clamp(factorAgachado, 0.1f, 1f);
    }

    public override float ObtenerMultiplicadorVelocidad(MotorMovimiento motor)
    {
        return motor != null && motor.EstaAgachado ? factorAgachado : 1f;
    }

    public override bool PermiteCorrer(MotorMovimiento motor)
    {
        return motor == null || !motor.EstaAgachado;
    }
}

/// <summary>
/// Modificador aplicado dentro de zonas de humo denso: dificulta avanzar y agota la resistencia más rápido.
/// </summary>
public class ModificadorVelocidadHumo : ModificadorVelocidadBase
{
    float intensidadHumo; // 0 a 1

    public override string NombreModificador => "Humo Denso";

    public ModificadorVelocidadHumo(float intensidadInicial = 1f)
    {
        ActualizarIntensidad(intensidadInicial);
    }

    public void ActualizarIntensidad(float intensidad)
    {
        intensidadHumo = Mathf.Clamp01(intensidad);
    }

    public override float ObtenerMultiplicadorVelocidad(MotorMovimiento motor)
    {
        // A máxima densidad reduce la velocidad hasta un 30%; agachado penaliza menos la visibilidad/respiración.
        float penalizacionMax = (motor != null && motor.EstaAgachado) ? 0.15f : 0.30f;
        return 1f - penalizacionMax * intensidadHumo;
    }

    public override float ObtenerMultiplicadorCostoEstamina(MotorMovimiento motor)
    {
        // Correr respirando humo consume hasta el doble de aire/estamina.
        return 1f + 1.1f * intensidadHumo;
    }
}

/// <summary>
/// Modificador por heridas o quemaduras graves (tanto para Jugador como para NPCs heridos).
/// </summary>
public class ModificadorVelocidadHerido : ModificadorVelocidadBase
{
    float severidad; // 0 = sano, 1 = crítico
    readonly bool bloquearSprintEnCritico;

    public override string NombreModificador => "Herido";

    public ModificadorVelocidadHerido(float severidadInicial = 0.5f, bool bloquearSprintEnCritico = true)
    {
        severidad = Mathf.Clamp01(severidadInicial);
        this.bloquearSprintEnCritico = bloquearSprintEnCritico;
    }

    public void EstablecerSeveridad(float nuevaSeveridad)
    {
        severidad = Mathf.Clamp01(nuevaSeveridad);
    }

    public override float ObtenerMultiplicadorVelocidad(MotorMovimiento motor)
    {
        return Mathf.Lerp(1f, 0.55f, severidad);
    }

    public override bool PermiteCorrer(MotorMovimiento motor)
    {
        if (!bloquearSprintEnCritico)
        {
            return true;
        }
        return severidad < 0.75f;
    }

    public override float ObtenerMultiplicadorCostoEstamina(MotorMovimiento motor)
    {
        return Mathf.Lerp(1f, 1.6f, severidad);
    }
}

/// <summary>
/// Modificador al cargar equipamiento pesado (ej. usar el extintor o asistir a una persona).
/// </summary>
public class ModificadorVelocidadCarga : ModificadorVelocidadBase
{
    readonly float factorVelocidad;
    readonly bool permiteSprint;

    public override string NombreModificador => "Carga / Equipo";

    public ModificadorVelocidadCarga(float factorVelocidad = 0.82f, bool permiteSprint = true)
    {
        this.factorVelocidad = Mathf.Clamp(factorVelocidad, 0.2f, 1f);
        this.permiteSprint = permiteSprint;
    }

    public override float ObtenerMultiplicadorVelocidad(MotorMovimiento motor) => factorVelocidad;

    public override bool PermiteCorrer(MotorMovimiento motor) => permiteSprint;

    public override float ObtenerMultiplicadorCostoEstamina(MotorMovimiento motor) => 1.35f;
}

/// <summary>
/// Modificador para NPCs en estado de pánico o adrenalina durante la evacuación.
/// </summary>
public class ModificadorVelocidadPanico : ModificadorVelocidadBase
{
    readonly float factorAdrenalina;
    readonly bool paralizado;

    public override string NombreModificador => "Pánico";

    public ModificadorVelocidadPanico(float factorAdrenalina = 1.15f, bool paralizado = false)
    {
        this.factorAdrenalina = Mathf.Max(0f, factorAdrenalina);
        this.paralizado = paralizado;
    }

    public override float ObtenerMultiplicadorVelocidad(MotorMovimiento motor)
    {
        return paralizado ? 0f : factorAdrenalina;
    }

    public override bool PermiteCorrer(MotorMovimiento motor) => !paralizado;
}
