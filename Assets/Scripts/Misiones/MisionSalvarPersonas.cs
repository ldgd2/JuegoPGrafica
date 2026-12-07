using UnityEngine;

/// <summary>
/// Misión obligatoria: encontrar y guiar al menos a N personas atrapadas, heridas o desorientadas
/// hasta el Punto de Encuentro en el patio.
/// </summary>
public class MisionSalvarPersonas : MisionBase
{
    [Header("Meta de Rescate")]
    [SerializeField] int personasRequeridas = 3;

    int personasSalvadas;

    public int PersonasRequeridas => personasRequeridas;
    public int PersonasSalvadas => personasSalvadas;

    void Reset()
    {
        tituloMision = "Salvar personas atrapadas/heridas";
        descripcionMision = "Encuentra a las personas heridas o atrapadas (pulsa E) y guíalas hasta el patio.";
        esObligatoriaParaExito = true;
    }

    public void RegistrarPersonaRescatada()
    {
        if (Estado != EstadoMision.EnProgreso)
        {
            return;
        }

        personasSalvadas++;
        NotificarCambio();

        if (personasSalvadas >= personasRequeridas)
        {
            CompletarMision();
        }
        else
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"Persona puesta a salvo ({personasSalvadas}/{personasRequeridas}).",
                TipoIndicacion.MisionCumplida,
                3.5f);
        }
    }

    public override string ObtenerProgresoTexto()
    {
        return $"{personasSalvadas}/{personasRequeridas}";
    }
}
