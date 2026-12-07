using UnityEngine;

/// <summary>
/// Zona trigger colocada dentro de un aula o laboratorio para la misión "Revisar que un aula quede vacía".
/// Si aún queda un NPC atrapado o desorientado sin guiar dentro del aula, avisa al jugador;
/// cuando el aula está despejada (o todos están siendo guiados), marca el aula como revisada.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ZonaRevisionAula : MonoBehaviour
{
    [SerializeField] string nombreAula = "Laboratorio / Aula 201";
    [SerializeField] bool soloDuranteEmergencia = true;

    Collider colisionadorAula;
    bool revisada;

    public bool EstaRevisada => revisada;

    void Awake()
    {
        colisionadorAula = GetComponent<Collider>();
        colisionadorAula.isTrigger = true;
    }

    void OnTriggerStay(Collider otro)
    {
        if (revisada)
        {
            return;
        }

        if (soloDuranteEmergencia && (GestorEmergencia.Instancia == null || !GestorEmergencia.Instancia.EmergenciaIniciada))
        {
            return;
        }

        if (otro.GetComponent<ControladorPrimeraPersona>() == null)
        {
            return;
        }

        if (QuedaPersonaSinAsistirDentro())
        {
            return;
        }

        revisada = true;
        MisionRevisarAulas mision = FindAnyObjectByType<MisionRevisarAulas>();
        if (mision != null)
        {
            mision.RegistrarAulaVerificada(nombreAula);
        }
        else
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"{nombreAula} verificada: no quedan personas atrás.",
                TipoIndicacion.MisionCumplida,
                3.5f);
        }
    }

    void OnTriggerEnter(Collider otro)
    {
        if (revisada || otro.GetComponent<ControladorPrimeraPersona>() == null)
        {
            return;
        }

        if (QuedaPersonaSinAsistirDentro())
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"¡Atención en {nombreAula}! Aún hay alguien aquí que necesita ayuda [E].",
                TipoIndicacion.Advertencia,
                4f);
        }
    }

    bool QuedaPersonaSinAsistirDentro()
    {
        if (colisionadorAula == null)
        {
            return false;
        }

        Bounds area = colisionadorAula.bounds;
        NPCBase[] todos = FindObjectsByType<NPCBase>();
        for (int i = 0; i < todos.Length; i++)
        {
            NPCBase npc = todos[i];
            if (npc == null || !npc.Salud.EstaVivo) continue;

            if (area.Contains(npc.transform.position))
            {
                if (npc.EstadoActual == EstadoNPC.AtrapadoOHerido || npc.EstadoActual == EstadoNPC.Desorientado)
                {
                    return true;
                }
            }
        }
        return false;
    }
}

/// <summary>
/// Misión extra: inspeccionar una o más aulas/laboratorios para verificar que quedaron vacíos.
/// </summary>
public class MisionRevisarAulas : MisionBase
{
    [SerializeField] int cantidadAulasARevisar = 1;
    int aulasRevisadas;

    void Reset()
    {
        tituloMision = "Revisar aulas vacías";
        descripcionMision = "Inspecciona las aulas designadas para confirmar que nadie quedó atrapado.";
        esObligatoriaParaExito = false;
    }

    public void RegistrarAulaVerificada(string nombreAula)
    {
        if (Estado != EstadoMision.EnProgreso)
        {
            return;
        }

        aulasRevisadas++;
        NotificarCambio();

        if (aulasRevisadas >= cantidadAulasARevisar)
        {
            CompletarMision();
        }
        else
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"{nombreAula} despejada ({aulasRevisadas}/{cantidadAulasARevisar}).",
                TipoIndicacion.Informativa,
                3.5f);
        }
    }

    public override string ObtenerProgresoTexto()
    {
        return $"{aulasRevisadas}/{cantidadAulasARevisar}";
    }
}
