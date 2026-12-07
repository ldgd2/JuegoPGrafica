using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Requerimiento 4.2: Propagación progresiva del fuego y del humo por zonas nuevas con el tiempo
/// empleando corrutinas. Si el foco origen se apaga con el extintor o se cierra una puerta cortafuego
/// intermedia, la propagación hacia esa rama se frena o detiene.
/// </summary>
public class PropagadorFuego : MonoBehaviour
{
    [Serializable]
    public class EtapaPropagacion
    {
        public string nombreZona = "Pasillo Piso 2";
        public float segundosDeRetraso = 8f;
        public Fuego focoOrigenRequerido;
        public PuertaCortafuego puertaQueFrena;
        public float segundosExtraSiPuertaCerrada = 18f;
        public Fuego[] nuevosFuegos;
        public ZonaHumo[] nuevasZonasHumo;
        public bool avisarAlJugador = true;
    }

    [Header("Secuencia de Propagación")]
    [SerializeField] EtapaPropagacion[] etapas;
    [SerializeField] bool iniciarConEmergencia = true;

    Coroutine corrutinaPropagacion;
    bool enEjecucion;

    void OnEnable()
    {
        if (iniciarConEmergencia)
        {
            GestorEmergencia.AlIniciarEmergenciaGlobal += IniciarPropagacion;
        }
    }

    void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= IniciarPropagacion;
    }

    void Start()
    {
        if (iniciarConEmergencia && GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            IniciarPropagacion();
        }
    }

    public void IniciarPropagacion()
    {
        if (enEjecucion || etapas == null || etapas.Length == 0)
        {
            return;
        }

        enEjecucion = true;
        corrutinaPropagacion = StartCoroutine(EjecutarPropagacionCorrutina());
    }

    IEnumerator EjecutarPropagacionCorrutina()
    {
        for (int i = 0; i < etapas.Length; i++)
        {
            EtapaPropagacion etapa = etapas[i];
            if (etapa == null) continue;

            float espera = Mathf.Max(0.5f, etapa.segundosDeRetraso);
            float transcurrido = 0f;

            while (transcurrido < espera)
            {
                float objetivoTotal = espera;
                if (etapa.puertaQueFrena != null && etapa.puertaQueFrena.EstaCerrada)
                {
                    objetivoTotal += etapa.segundosExtraSiPuertaCerrada;
                }

                if (transcurrido >= objetivoTotal)
                {
                    break;
                }

                transcurrido += Time.deltaTime;
                yield return null;
            }

            // Si el jugador apagó a tiempo el foco origen con el extintor, evitó que el fuego salte a esta zona.
            if (etapa.focoOrigenRequerido != null && !etapa.focoOrigenRequerido.Encendido)
            {
                continue;
            }

            if (etapa.nuevosFuegos != null)
            {
                for (int f = 0; f < etapa.nuevosFuegos.Length; f++)
                {
                    if (etapa.nuevosFuegos[f] != null)
                    {
                        etapa.nuevosFuegos[f].gameObject.SetActive(true);
                        etapa.nuevosFuegos[f].Encender();
                    }
                }
            }

            if (etapa.nuevasZonasHumo != null)
            {
                for (int h = 0; h < etapa.nuevasZonasHumo.Length; h++)
                {
                    if (etapa.nuevasZonasHumo[h] != null)
                    {
                        etapa.nuevasZonasHumo[h].gameObject.SetActive(true);
                        etapa.nuevasZonasHumo[h].ActivarZonaHumo();
                    }
                }
            }

            if (etapa.avisarAlJugador && !string.IsNullOrEmpty(etapa.nombreZona))
            {
                GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                    $"¡El incendio y el humo se propagaron hacia {etapa.nombreZona}!",
                    TipoIndicacion.Advertencia,
                    4f);
            }
        }
    }
}
