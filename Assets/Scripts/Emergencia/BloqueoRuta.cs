using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Requerimiento 4.3: Ruta o salida que queda bloqueada durante la emergencia (por derrumbe, fuego grande
/// o humo denso). Activa un <see cref="NavMeshObstacle"/> con Carve para que las 20+ personas con NavMesh
/// recalculen automáticamente su camino hacia otra salida, y actualiza las señales de salida asociadas.
/// </summary>
[RequireComponent(typeof(NavMeshObstacle))]
public class BloqueoRuta : MonoBehaviour
{
    public static event Action<BloqueoRuta> AlBloquearseRutaGlobal;

    [Header("Temporización del Bloqueo")]
    [SerializeField] string nombreRutaOSalida = "Pasillo Principal";
    [SerializeField] bool activarConTemporizadorEmergencia = true;
    [SerializeField] float segundosTrasInicioEmergencia = 10f;

    [Header("Elementos del Bloqueo")]
    [Tooltip("Objetos visuales/colisionadores del derrumbe, escombros o bloqueo físico.")]
    [SerializeField] GameObject[] objetosObstaculoFisico;
    [SerializeField] Fuego[] fuegosDelBloqueo;
    [SerializeField] ControladorSenalSalida[] senalesAfectadas;
    [SerializeField] AudioSource sonidoDerrumbe;

    NavMeshObstacle obstaculoNavMesh;
    bool bloqueado;

    public bool EstaBloqueado => bloqueado;

    void Awake()
    {
        obstaculoNavMesh = GetComponent<NavMeshObstacle>();
        obstaculoNavMesh.carving = true;
        obstaculoNavMesh.carveOnlyStationary = false;
        obstaculoNavMesh.enabled = false;

        EstablecerObjetosFisicos(false);
    }

    void OnEnable()
    {
        if (activarConTemporizadorEmergencia)
        {
            GestorEmergencia.AlIniciarEmergenciaGlobal += ProgramarBloqueo;
        }
    }

    void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= ProgramarBloqueo;
    }

    void Start()
    {
        if (activarConTemporizadorEmergencia && GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            ProgramarBloqueo();
        }
    }

    void ProgramarBloqueo()
    {
        if (bloqueado)
        {
            return;
        }
        StartCoroutine(EsperarYBloquearCorrutina());
    }

    IEnumerator EsperarYBloquearCorrutina()
    {
        if (segundosTrasInicioEmergencia > 0f)
        {
            yield return new WaitForSeconds(segundosTrasInicioEmergencia);
        }
        ActivarBloqueo();
    }

    public void ActivarBloqueo()
    {
        if (bloqueado)
        {
            return;
        }

        bloqueado = true;
        obstaculoNavMesh.enabled = true;
        obstaculoNavMesh.carving = true;

        EstablecerObjetosFisicos(true);

        if (fuegosDelBloqueo != null)
        {
            for (int i = 0; i < fuegosDelBloqueo.Length; i++)
            {
                if (fuegosDelBloqueo[i] != null)
                {
                    fuegosDelBloqueo[i].gameObject.SetActive(true);
                    fuegosDelBloqueo[i].Encender();
                }
            }
        }

        if (senalesAfectadas != null)
        {
            for (int i = 0; i < senalesAfectadas.Length; i++)
            {
                if (senalesAfectadas[i] != null)
                {
                    senalesAfectadas[i].CambiarEstado(EstadoSenalSalida.SalidaBloqueada);
                }
            }
        }

        if (sonidoDerrumbe != null)
        {
            sonidoDerrumbe.Play();
        }

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"¡{nombreRutaOSalida} bloqueado! Busca una ruta o salida de emergencia alternativa.",
            TipoIndicacion.PeligroCritico,
            5f);

        AlBloquearseRutaGlobal?.Invoke(this);
    }

    void EstablecerObjetosFisicos(bool activos)
    {
        if (objetosObstaculoFisico == null)
        {
            return;
        }

        for (int i = 0; i < objetosObstaculoFisico.Length; i++)
        {
            if (objetosObstaculoFisico[i] != null)
            {
                objetosObstaculoFisico[i].SetActive(activos);
            }
        }
    }
}
