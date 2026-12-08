using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Lo que lleva encima cada persona: extintor (con su carga), tubo/barra de metal y botiquines.
/// - En un NPC son solo datos: al tomar su control, pasan a ser tuyos.
/// - En el jugador, el extintor y el tubo son las herramientas reales; los botiquines se usan con [H].
/// - Al morir, todo queda en el cuerpo (<see cref="CuerpoSaqueable"/>) y se puede recoger con [E].
/// </summary>
public class InventarioPersona : MonoBehaviour
{
    public bool TieneExtintor;
    public float LitrosExtintor;
    public float CapacidadExtintor = 6f;
    public bool TieneTubo;
    public int Botiquines;

    const float CuracionBotiquin = 50f;
    bool esJugador;
    GUIStyle estilo;

    public bool EstaVacio => !TieneExtintor && !TieneTubo && Botiquines <= 0;

    void Awake()
    {
        esJugador = GetComponent<ControladorPrimeraPersona>() != null;
    }

    /// <summary>Equipo inicial al azar según el rol.</summary>
    public void GenerarAlAzar(bool docente)
    {
        TieneExtintor = Random.value < (docente ? 0.5f : 0.18f);
        if (TieneExtintor)
        {
            CapacidadExtintor = 6f;
            LitrosExtintor = CapacidadExtintor * Random.Range(0.55f, 1f);
        }
        TieneTubo = !docente && Random.value < 0.12f;
        Botiquines = Random.value < (docente ? 0.9f : 0.28f) ? 1 : 0;
    }

    public void CopiarDe(InventarioPersona o)
    {
        TieneExtintor = o.TieneExtintor;
        LitrosExtintor = o.LitrosExtintor;
        CapacidadExtintor = o.CapacidadExtintor;
        TieneTubo = o.TieneTubo;
        Botiquines = o.Botiquines;
    }

    public string Resumen()
    {
        List<string> cosas = new List<string>();
        if (TieneExtintor) cosas.Add($"extintor {Mathf.RoundToInt(LitrosExtintor / Mathf.Max(0.1f, CapacidadExtintor) * 100f)}%");
        if (TieneTubo) cosas.Add("barra de metal");
        if (Botiquines > 0) cosas.Add(Botiquines == 1 ? "botiquín" : $"{Botiquines} botiquines");
        return cosas.Count == 0 ? "nada" : string.Join(", ", cosas);
    }

    // ─────────────────────────────── Jugador ───────────────────────────────

    /// <summary>Lee el estado real de las herramientas del jugador hacia estos datos.</summary>
    public void SincronizarDesdeHerramientas()
    {
        ControladorExtintor ext = GetComponent<ControladorExtintor>();
        TieneExtintor = ext != null && ext.TieneExtintor;
        LitrosExtintor = TieneExtintor ? ext.CombustibleActualLitros : 0f;
        CapacidadExtintor = ext != null ? ext.CapacidadMaximaLitros : 6f;
        HerramientaContundente tubo = GetComponent<HerramientaContundente>();
        TieneTubo = tubo != null && tubo.EstaPoseida;
    }

    /// <summary>Entrega las herramientas reales al jugador según estos datos.</summary>
    public void AplicarAHerramientas()
    {
        ControladorExtintor ext = GetComponent<ControladorExtintor>();
        if (TieneExtintor)
        {
            if (ext == null) ext = gameObject.AddComponent<ControladorExtintor>();
            ext.EquiparExtintorConLitros(LitrosExtintor, CapacidadExtintor);
        }
        else if (ext != null && ext.TieneExtintor)
        {
            ext.Desposeer();
        }

        HerramientaContundente tubo = GetComponent<HerramientaContundente>();
        if (TieneTubo)
        {
            if (tubo == null) tubo = gameObject.AddComponent<HerramientaContundente>();
            if (!tubo.EstaPoseida) tubo.AdquirirTubo();
        }
        else if (tubo != null && tubo.EstaPoseida)
        {
            tubo.Desposeer();
        }
    }

    /// <summary>El jugador pierde todo (queda en su cuerpo).</summary>
    public void VaciarJugador()
    {
        TieneExtintor = false;
        LitrosExtintor = 0f;
        TieneTubo = false;
        Botiquines = 0;
        AplicarAHerramientas();
    }

    void Update()
    {
        if (!esJugador || Keyboard.current == null || !Keyboard.current.hKey.wasPressedThisFrame)
        {
            return;
        }
        SaludJugador salud = GetComponent<SaludJugador>();
        if (Botiquines <= 0 || salud == null || !salud.EstaVivo)
        {
            return;
        }
        if (salud.PorcentajeVida > 0.97f)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("No estás herido.", TipoIndicacion.Informativa, 2f);
            return;
        }
        Botiquines--;
        salud.Curar(CuracionBotiquin);
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("Usaste un botiquín (+50 de vida).", TipoIndicacion.MisionCumplida, 2.5f);
    }

    void OnGUI()
    {
        if (!esJugador || Botiquines <= 0) return;
        if (estilo == null) estilo = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
        GUI.color = new Color(0, 0, 0, 0.55f);
        GUI.DrawTexture(new Rect(14, Screen.height - 150, 190, 26), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(22, Screen.height - 148, 190, 24), $"<color=#ff6b6b><b>+</b></color> Botiquín x{Botiquines}  <b>[H]</b>", estilo);
    }
}

/// <summary>
/// Cuerpo de una persona fallecida con lo que llevaba encima. [E] para tomar sus cosas.
/// </summary>
public class CuerpoSaqueable : MonoBehaviour, IInteractuable
{
    string nombre;
    readonly DatosInventario contenido = new DatosInventario();

    public static CuerpoSaqueable Crear(GameObject cuerpo, string nombrePersona, InventarioPersona origen)
    {
        CuerpoSaqueable c = cuerpo.GetComponent<CuerpoSaqueable>();
        if (c == null) c = cuerpo.AddComponent<CuerpoSaqueable>();
        c.nombre = nombrePersona;
        if (origen != null)
        {
            c.contenido.TieneExtintor = origen.TieneExtintor;
            c.contenido.LitrosExtintor = origen.LitrosExtintor;
            c.contenido.CapacidadExtintor = origen.CapacidadExtintor;
            c.contenido.TieneTubo = origen.TieneTubo;
            c.contenido.Botiquines = origen.Botiquines;
        }
        return c;
    }

    public string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        return contenido.Vacio
            ? $"{nombre} (sin pertenencias)"
            : $"[E] Revisar a {nombre}: {contenido.Resumen()}";
    }

    public bool PuedeInteractuar(InteractorJugador interactor)
    {
        return !contenido.Vacio;
    }

    public void Interactuar(InteractorJugador interactor)
    {
        InventarioPersona inv = interactor.GetComponent<InventarioPersona>();
        if (inv == null) inv = interactor.gameObject.AddComponent<InventarioPersona>();
        inv.SincronizarDesdeHerramientas();

        List<string> tomado = new List<string>();
        if (contenido.Botiquines > 0)
        {
            inv.Botiquines += contenido.Botiquines;
            tomado.Add(contenido.Botiquines == 1 ? "un botiquín" : $"{contenido.Botiquines} botiquines");
            contenido.Botiquines = 0;
        }
        if (contenido.TieneTubo && !inv.TieneTubo)
        {
            inv.TieneTubo = true;
            contenido.TieneTubo = false;
            tomado.Add("la barra de metal");
        }
        if (contenido.TieneExtintor && (!inv.TieneExtintor || contenido.LitrosExtintor > inv.LitrosExtintor + 0.2f))
        {
            // Intercambia: te llevas el más cargado y dejas el tuyo.
            bool dejas = inv.TieneExtintor;
            float tusLitros = inv.LitrosExtintor, tuCapacidad = inv.CapacidadExtintor;
            inv.TieneExtintor = true;
            inv.LitrosExtintor = contenido.LitrosExtintor;
            inv.CapacidadExtintor = contenido.CapacidadExtintor;
            contenido.TieneExtintor = dejas;
            contenido.LitrosExtintor = tusLitros;
            contenido.CapacidadExtintor = tuCapacidad;
            tomado.Add("el extintor");
        }
        inv.AplicarAHerramientas();

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            tomado.Count > 0 ? $"Tomaste de {nombre}: {string.Join(", ", tomado)}." : "No hay nada que te sirva.",
            TipoIndicacion.Informativa, 3f);
    }
}

/// <summary>Contenido guardado en un cuerpo.</summary>
public class DatosInventario
{
    public bool TieneExtintor;
    public float LitrosExtintor;
    public float CapacidadExtintor = 6f;
    public bool TieneTubo;
    public int Botiquines;

    public bool Vacio => !TieneExtintor && !TieneTubo && Botiquines <= 0;

    public string Resumen()
    {
        List<string> cosas = new List<string>();
        if (TieneExtintor) cosas.Add($"extintor {Mathf.RoundToInt(LitrosExtintor / Mathf.Max(0.1f, CapacidadExtintor) * 100f)}%");
        if (TieneTubo) cosas.Add("barra de metal");
        if (Botiquines > 0) cosas.Add(Botiquines == 1 ? "botiquín" : $"{Botiquines} botiquines");
        return cosas.Count == 0 ? "nada" : string.Join(", ", cosas);
    }
}
