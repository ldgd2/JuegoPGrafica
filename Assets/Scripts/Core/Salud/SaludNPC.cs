using UnityEngine;

/// <summary>
/// Salud polimórfica para NPCs del simulacro.
/// A medida que reciben daño por humo o fuego se vuelven más lentos (<see cref="ModificadorVelocidadHerido"/>),
/// y si su vida llega a 0 caen incapacitados y se registran como bajas en el simulacro.
/// </summary>
public class SaludNPC : SaludBase
{
    [Header("Efectos en NPC")]
    [SerializeField] MotorMovimiento motorMovimiento;
    [SerializeField] float umbralHerida = 0.65f;
    [SerializeField] bool inclinarCuerpoAlCaer = true;

    ModificadorVelocidadHerido modificadorHerida;
    bool modificadorActivo;

    protected override void Awake()
    {
        base.Awake();
        if (motorMovimiento == null)
        {
            motorMovimiento = GetComponent<MotorMovimiento>();
        }
        modificadorHerida = new ModificadorVelocidadHerido(0f, bloquearSprintEnCritico: true);
    }

    protected override void AlProcesarDano(InfoDano info, float danoAplicado)
    {
        ActualizarPenalizacionHerida();
    }

    public override void Curar(float cantidad)
    {
        base.Curar(cantidad);
        ActualizarPenalizacionHerida();
    }

    void ActualizarPenalizacionHerida()
    {
        if (motorMovimiento == null)
        {
            return;
        }

        if (PorcentajeVida < umbralHerida)
        {
            float severidad = 1f - (PorcentajeVida / Mathf.Max(0.05f, umbralHerida));
            modificadorHerida.EstablecerSeveridad(severidad);
            if (!modificadorActivo)
            {
                motorMovimiento.AgregarModificador(modificadorHerida);
                modificadorActivo = true;
            }
        }
        else if (modificadorActivo)
        {
            motorMovimiento.QuitarModificador(modificadorHerida);
            modificadorActivo = false;
        }
    }

    protected override void AlMorir(TipoDano causa)
    {
        if (motorMovimiento != null)
        {
            motorMovimiento.Detener();
            motorMovimiento.enabled = false;
        }

        NPCBase npc = GetComponent<NPCBase>();
        if (npc != null)
        {
            npc.NotificarIncapacitado(causa);
        }

        if (inclinarCuerpoAlCaer)
        {
            transform.rotation = Quaternion.Euler(85f, transform.eulerAngles.y, 0f);
        }

        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.RegistrarBajaNPC(npc);
        }
    }
}
