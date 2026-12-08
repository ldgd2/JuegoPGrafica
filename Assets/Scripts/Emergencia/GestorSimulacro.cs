using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Resumen estructurado que se entrega a <see cref="PantallaResultados"/> al concluir el simulacro.
/// </summary>
public struct DatosResultadoSimulacro
{
    public bool FueExitoso;
    public string MotivoResultado;
    public float TiempoEvacuacionSegundos;
    public int PersonasEspecialesSalvadas;
    public int MetaPersonasEspeciales;
    public int TotalPersonasEvacuadas;
    public int TotalPersonasEdificio;
    public int BajasTotales;
    public int MisionesCumplidas;
    public int TotalMisiones;
    public List<string> DetalleMisiones;
}

/// <summary>
/// Coordinador central del simulacro de incendio en la FICCT.
/// Contabiliza el cronómetro de evacuación, personas evacuadas, heridos/desorientados rescatados,
/// misiones cumplidas y evalúa si el simulacro fue un éxito o un fracaso.
/// </summary>
public class GestorSimulacro : MonoBehaviour
{
    public static GestorSimulacro Instancia { get; private set; }

    [Header("Parámetros de Evaluación")]
    [Tooltip("Cantidad mínima de personas heridas/atrapadas/desorientadas a salvar (si existen en la escena).")]
    [SerializeField] int metaMinimaRescates = 3;
    [Tooltip("Tiempo límite opcional en segundos (0 = sin límite fijo, solo supervivencia).")]
    [SerializeField] float tiempoLimiteSegundos = 0f;
    [SerializeField] PantallaResultados pantallaResultados;

    readonly List<NPCBase> npcsRegistrados = new List<NPCBase>();
    readonly HashSet<NPCBase> npcsEvacuados = new HashSet<NPCBase>();
    readonly HashSet<NPCBase> npcsEspecialesSalvados = new HashSet<NPCBase>();
    readonly HashSet<NPCBase> npcsCaidos = new HashSet<NPCBase>();
    readonly List<MisionBase> misiones = new List<MisionBase>();

    MisionSalvarPersonas misionSalvar;
    bool emergenciaActiva;
    bool simulacroFinalizado;

    public bool EmergenciaActiva => emergenciaActiva;
    public bool SimulacroFinalizado => simulacroFinalizado;
    public float TiempoEvacuacion { get; private set; }
    public int TotalPersonasRegistradas => npcsRegistrados.Count;
    public int PersonasEvacuadasTotal => npcsEvacuados.Count;
    public int PersonasEspecialesSalvadas => npcsEspecialesSalvados.Count;
    public int BajasNPC => npcsCaidos.Count;
    public IReadOnlyList<MisionBase> Misiones => misiones;

    public int MetaPersonasASalvar
    {
        get
        {
            if (misionSalvar != null)
            {
                return misionSalvar.PersonasRequeridas;
            }

            int especialesEnEscena = ContarNPCsEspecialesEnEscena();
            return especialesEnEscena > 0 ? Mathf.Min(metaMinimaRescates, especialesEnEscena) : 0;
        }
    }

    public void ConfigurarTiempoLimite(float segundos)
    {
        tiempoLimiteSegundos = Mathf.Max(0f, segundos);
    }

    public float TiempoLimiteSegundos => tiempoLimiteSegundos;

    public static GestorSimulacro ObtenerOCrear()
    {
        if (Instancia != null)
        {
            return Instancia;
        }

        Instancia = FindAnyObjectByType<GestorSimulacro>();
        if (Instancia == null)
        {
            GameObject go = new GameObject("GestorSimulacro");
            Instancia = go.AddComponent<GestorSimulacro>();
        }
        return Instancia;
    }

    void Awake()
    {
        if (Instancia != null && Instancia != this)
        {
            Destroy(gameObject);
            return;
        }

        Instancia = this;
    }

    void OnEnable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal += AlIniciarEmergencia;
    }

    void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= AlIniciarEmergencia;
    }

    void Start()
    {
        // Descubre automáticamente NPCs y Misiones que ya estaban en la escena antes de Awake
        NPCBase[] existentes = FindObjectsByType<NPCBase>();
        for (int i = 0; i < existentes.Length; i++)
        {
            RegistrarNPC(existentes[i]);
        }

        MisionBase[] misionesEscena = FindObjectsByType<MisionBase>();
        for (int i = 0; i < misionesEscena.Length; i++)
        {
            RegistrarMision(misionesEscena[i]);
        }

        if (GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            AlIniciarEmergencia();
        }
    }

    void Update()
    {
        if (!emergenciaActiva || simulacroFinalizado)
        {
            return;
        }

        TiempoEvacuacion += Time.deltaTime;

        if (tiempoLimiteSegundos > 0f && TiempoEvacuacion >= tiempoLimiteSegundos)
        {
            CerrarSimulacro(false, "Se agotó el tiempo máximo permitido para evacuar el edificio.");
        }
    }

    void AlIniciarEmergencia()
    {
        if (emergenciaActiva)
        {
            return;
        }

        emergenciaActiva = true;
        TiempoEvacuacion = 0f;
    }

    public void RegistrarNPC(NPCBase npc)
    {
        if (npc != null && !npcsRegistrados.Contains(npc))
        {
            npcsRegistrados.Add(npc);
        }
    }

    public void RegistrarMision(MisionBase mision)
    {
        if (mision == null || misiones.Contains(mision))
        {
            return;
        }

        misiones.Add(mision);
        if (mision is MisionSalvarPersonas salvar)
        {
            misionSalvar = salvar;
        }
    }

    public void RegistrarNPCEvacuado(NPCBase npc)
    {
        if (npc == null)
        {
            return;
        }

        RegistrarNPC(npc);
        if (!npcsEvacuados.Add(npc))
        {
            return;
        }

        if (npc.CuentaComoRescateEspecial || npc.FueGuiadoPorJugador)
        {
            if (npcsEspecialesSalvados.Add(npc) && misionSalvar != null)
            {
                misionSalvar.RegistrarPersonaRescatada();
            }
        }
    }

    /// <summary>La persona pasa a ser controlada por el jugador: deja de contarse como NPC.</summary>
    public void QuitarNPC(NPCBase npc)
    {
        npcsRegistrados.Remove(npc);
        npcsEvacuados.Remove(npc);
    }

    public void RegistrarBajaNPC(NPCBase npc)
    {
        if (npc != null)
        {
            npcsCaidos.Add(npc);
        }
    }

    int ContarNPCsEspecialesEnEscena()
    {
        int cuenta = 0;
        for (int i = 0; i < npcsRegistrados.Count; i++)
        {
            if (npcsRegistrados[i] != null && npcsRegistrados[i].CuentaComoRescateEspecial)
            {
                cuenta++;
            }
        }
        return cuenta;
    }

    /// <summary>
    /// Llamado cuando el jugador llega vivo al Punto de Encuentro (Patio) durante la emergencia.
    /// </summary>
    public void FinalizarPorLlegadaJugador()
    {
        if (simulacroFinalizado)
        {
            return;
        }

        // Si algún NPC rescatado venía siguiendo de cerca al jugador al entrar al patio, lo ponemos a salvo también.
        MarcarSeguidoresCercanosASalvo();

        int metaEspeciales = MetaPersonasASalvar;
        bool cumplioRescates = PersonasEspecialesSalvadas >= metaEspeciales;

        bool cumplioMisionesObligatorias = true;
        string misionFaltante = string.Empty;
        for (int i = 0; i < misiones.Count; i++)
        {
            MisionBase m = misiones[i];
            if (m != null && m.EsObligatoria && !m.EstaCompletada)
            {
                cumplioMisionesObligatorias = false;
                misionFaltante = m.Titulo;
                break;
            }
        }

        bool exito = cumplioRescates && cumplioMisionesObligatorias;
        string motivo;
        if (exito)
        {
            motivo = "Llegaste a salvo al Punto de Encuentro en el patio cumpliendo los objetivos de evacuación.";
        }
        else if (!cumplioRescates)
        {
            motivo = $"Evacuaste al patio, pero quedaron personas atrapadas sin rescatar ({PersonasEspecialesSalvadas}/{metaEspeciales}).";
        }
        else
        {
            motivo = $"Evacuaste al patio, pero faltó completar la misión obligatoria: {misionFaltante}.";
        }

        CerrarSimulacro(exito, motivo);
    }

    public void FinalizarPorMuerteJugador(string causaMuerte)
    {
        if (simulacroFinalizado)
        {
            return;
        }

        CerrarSimulacro(false, $"No lograste evacuar el edificio: {causaMuerte}.");
    }

    void MarcarSeguidoresCercanosASalvo()
    {
        ControladorPrimeraPersona jugador = FindAnyObjectByType<ControladorPrimeraPersona>();
        if (jugador == null)
        {
            return;
        }

        for (int i = 0; i < npcsRegistrados.Count; i++)
        {
            NPCBase npc = npcsRegistrados[i];
            if (npc != null && npc.EstadoActual == EstadoNPC.SiguiendoJugador)
            {
                if (Vector3.Distance(npc.transform.position, jugador.transform.position) <= 9f)
                {
                    npc.MarcarASalvo();
                }
            }
        }
    }

    void CerrarSimulacro(bool exito, string motivo)
    {
        simulacroFinalizado = true;

        ControladorPrimeraPersona jugador = FindAnyObjectByType<ControladorPrimeraPersona>();
        if (jugador != null)
        {
            jugador.Detener();
            jugador.enabled = false;
        }

        if (GestorIndicaciones.Instancia != null)
        {
            GestorIndicaciones.Instancia.OcultarHUD();
        }

        int cumplidas = 0;
        List<string> detalle = new List<string>();
        for (int i = 0; i < misiones.Count; i++)
        {
            MisionBase m = misiones[i];
            if (m == null) continue;

            if (m.EstaCompletada) cumplidas++;
            string etiqueta = m.EstaCompletada ? "CUMPLIDA" : "NO CUMPLIDA";
            detalle.Add($"• {m.Titulo} ({m.ObtenerProgresoTexto()}) — [{etiqueta}]");
        }

        DatosResultadoSimulacro datos = new DatosResultadoSimulacro
        {
            FueExitoso = exito,
            MotivoResultado = motivo,
            TiempoEvacuacionSegundos = TiempoEvacuacion,
            PersonasEspecialesSalvadas = PersonasEspecialesSalvadas,
            MetaPersonasEspeciales = MetaPersonasASalvar,
            TotalPersonasEvacuadas = PersonasEvacuadasTotal,
            TotalPersonasEdificio = TotalPersonasRegistradas,
            BajasTotales = Mathf.Max(BajasNPC, RegistroBajas.Cantidad),
            MisionesCumplidas = cumplidas,
            TotalMisiones = misiones.Count,
            DetalleMisiones = detalle
        };

        // Sin resumen de números: la cámara de muertes recorre a cada persona que no salió y
        // termina con "pulsa R para reiniciar" (o, si salió todo perfecto, se despide y cierra el juego).
        CamaraMuertes.Reproducir(datos, null);
    }

    public void ReiniciarSimulacro()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public string FormatearTiempo(float segundosTotales)
    {
        int minutos = Mathf.FloorToInt(segundosTotales / 60f);
        float segundos = segundosTotales - minutos * 60f;
        return $"{minutos:00}:{segundos:00.0} s";
    }
}
