using UnityEngine;

/// <summary>
/// Personaje especial: El Decano de la FICCT (Ing. Peinado), ubicado en su oficina del Decanato.
/// Hereda de <see cref="NPCAtrapadoHerido"/> y sobrescribe polimórficamente la categoría
/// y puntuación máxima (100 pts) al ser rescatado y llevado a salvo al patio.
/// </summary>
public class NPCDecano : NPCAtrapadoHerido
{
    public const int PuntosDecano = 100;

    public override CategoriaRescateNPC CategoriaRescate => CategoriaRescateNPC.Decano;
    public override int PuntosAlSalvar => PuntosDecano;

    protected override void Awake()
    {
        iniciarInclinadoEnSuelo = false;
        segundosHastaDesangrarse = 9999f;
        puedeCorrerConEsfuerzo = true;
        severidadHerida = 0.15f;
        base.Awake();
        descripcionPersona = "Decano";
        ConfigurarPuntuacionRescate(CategoriaRescateNPC.Decano, PuntosDecano);
    }

    protected override void IniciarEstadoInicial()
    {
        base.IniciarEstadoInicial();
        PersonaAnimada persona = PersonaAnimada.De(this);
        if (persona != null) persona.Tendido = false;
        if (CoordenadasFICCT.Listo)
        {
            Vector3 frente = CoordenadasFICCT.Direccion(0f, -1f, 0f);
            if (frente.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(frente, Vector3.up);
            }
        }
    }

    public override string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor))
        {
            return EstadoActual == EstadoNPC.SiguiendoJugador
                ? "El Decano te sigue hacia la salida (+100 pts al salvarlo)"
                : string.Empty;
        }

        return $"[E] Rescatar al Decano (+{PuntosDecano} pts · vida {Mathf.RoundToInt(salud.PorcentajeVida * 100f)}%)";
    }

    public override void Interactuar(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor) || interactor == null)
        {
            return;
        }

        AuxiliarPor(interactor.transform);

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"¡Has auxiliado al Decano! Llévalo al patio de encuentro (+{PuntosDecano} pts).",
            TipoIndicacion.MisionCumplida,
            5f);
    }
}
